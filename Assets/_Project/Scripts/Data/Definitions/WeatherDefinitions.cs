using System;
using System.Collections.Generic;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Cómo se pinta un estado del tiempo sobre el plano de operaciones (0.0.81).</summary>
    public enum WeatherVisual
    {
        Clear = 0,
        Overcast = 1,
        Rain = 2,
        Fog = 3,
        Storm = 4,
        Frost = 5,
        Wind = 6,
    }

    /// <summary>Paso posible de un estado del tiempo a otro, con su peso relativo.</summary>
    public sealed class WeatherTransition
    {
        internal WeatherTransition(string targetId, double weight)
        {
            TargetId = targetId;
            Weight = weight;
        }

        public string TargetId { get; }

        public WeatherDefinition Target { get; internal set; }

        public double Weight { get; }
    }

    /// <summary>Estado del tiempo en el teatro de operaciones (weather.json, 0.0.81).</summary>
    public sealed class WeatherDefinition : IDefinition
    {
        private readonly List<WeatherTransition> _next = new List<WeatherTransition>();
        private readonly List<DayPhase> _onset = new List<DayPhase>();
        private IReadOnlyList<StatModifier> _effects = Array.Empty<StatModifier>();

        public string Id { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        /// <summary>Abreviatura del reloj y de la barra superior (hasta 5 caracteres).</summary>
        public string Abbreviation { get; set; } = string.Empty;

        public int Order { get; set; }

        /// <summary>Consecuencia principal en una frase corta ("VISIBILIDAD REDUCIDA").</summary>
        public string Summary { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        /// <summary>Gravedad para el mando: 0 sin efectos de entidad, 1 moderada, 2 seria, 3 grave.</summary>
        public int Severity { get; set; }

        public WeatherVisual Visual { get; set; }

        /// <summary>Intensidad del tinte sobre el plano [0, 1].</summary>
        public double Intensity { get; set; }

        /// <summary>Duración mínima en horas de campaña.</summary>
        public double MinHours { get; set; }

        /// <summary>Duración máxima en horas de campaña.</summary>
        public double MaxHours { get; set; }

        /// <summary>Estado con el que abre la campaña (uno solo en el catálogo).</summary>
        public bool Initial { get; set; }

        /// <summary>Suspende los despegues del puente aéreo mientras dura.</summary>
        public bool Grounded { get; set; }

        /// <summary>Modificadores porcentuales que impone mientras dura.</summary>
        public IReadOnlyList<StatModifier> Effects
        {
            get => _effects;
            set => _effects = value ?? Array.Empty<StatModifier>();
        }

        /// <summary>Fases del día en que puede empezar (vacío: en cualquiera).</summary>
        public IReadOnlyList<DayPhase> Onset => _onset;

        public IReadOnlyList<WeatherTransition> Next => _next;

        public int Index { get; internal set; }

        public bool AllowsOnset(DayPhase phase) => _onset.Count == 0 || _onset.Contains(phase);

        /// <summary>Porcentaje sobre la estadística (0 si el estado no la toca).</summary>
        public double Effect(string stat)
        {
            double sum = 0;
            for (int i = 0; i < _effects.Count; i++)
            {
                if (string.Equals(_effects[i].Stat, stat, StringComparison.Ordinal)) sum += _effects[i].Value;
            }

            return sum;
        }

        internal void AddOnset(DayPhase phase)
        {
            if (!_onset.Contains(phase)) _onset.Add(phase);
        }

        internal void AddNext(string target, double weight) => _next.Add(new WeatherTransition(target, weight));
    }

    /// <summary>Estados del tiempo resueltos: estado inicial, pasos enlazados y orden de presentación.</summary>
    public sealed class WeatherCatalog
    {
        private readonly List<WeatherDefinition> _all;
        private readonly Dictionary<string, WeatherDefinition> _byId = new Dictionary<string, WeatherDefinition>(StringComparer.Ordinal);

        public WeatherCatalog(IReadOnlyList<WeatherDefinition> all)
        {
            _all = new List<WeatherDefinition>(all ?? Array.Empty<WeatherDefinition>());
            for (int i = 0; i < _all.Count; i++)
            {
                WeatherDefinition d = _all[i];
                d.Index = i;
                _byId[d.Id] = d;
                if (d.Initial && Initial == null) Initial = d;
            }

            for (int i = 0; i < _all.Count; i++)
            {
                IReadOnlyList<WeatherTransition> next = _all[i].Next;
                for (int k = 0; k < next.Count; k++)
                {
                    WeatherDefinition target;
                    if (_byId.TryGetValue(next[k].TargetId, out target)) next[k].Target = target;
                }
            }

            if (Initial == null && _all.Count > 0) Initial = _all[0];
        }

        public IReadOnlyList<WeatherDefinition> All => _all;

        public int Count => _all.Count;

        public bool IsEmpty => _all.Count == 0;

        public WeatherDefinition Initial { get; }

        public WeatherDefinition Get(string id)
        {
            WeatherDefinition d;
            return id != null && _byId.TryGetValue(id, out d) ? d : null;
        }
    }
}

namespace Retaguardia.Data.Definitions
{
    /// <summary>Rótulos de los efectos del tiempo para partes, fichas y avisos (0.0.81).</summary>
    public static class WeatherEffects
    {
        public static string Label(string stat) => KnownLabel(stat) ?? stat.ToUpperInvariant();

        /// <summary>El mismo texto que <see cref="Label"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.87).</summary>
        public static Core.Text.TextComposer AddLabel(Core.Text.TextComposer into, string stat)
        {
            string known = KnownLabel(stat);
            return known != null ? into.Add(known) : into.AddUpperInvariant(stat);
        }

        private static string KnownLabel(string stat)
        {
            switch (stat)
            {
                case StatKeys.LogisticsSpeed: return "VELOCIDAD EN RUTA";
                case StatKeys.TrackSpeed: return "VELOCIDAD EN PISTAS";
                case StatKeys.LogisticsRisk: return "RIESGO EN RUTA";
                case StatKeys.LogisticsBreakdown: return "AVERÍAS EN RUTA";
                case StatKeys.LogisticsFuelUse: return "CONSUMO DE GASÓLEO";
                case StatKeys.AirThreat: return "FUEGO ANTIAÉREO";
                case StatKeys.AirScatter: return "DISPERSIÓN DE LANZAMIENTOS";
                case StatKeys.RadioRange: return "ALCANCE DE RADIO";
                case StatKeys.CombatWatch: return "VIGILANCIA DE ACCESOS";
                case StatKeys.FortificationDecay: return "DESGASTE DE POSICIONES";
                default: return null;
            }
        }

        /// <summary>"+30 %" o "−15 %".</summary>
        public static string Percent(double value)
        {
            int p = (int)Math.Round(value * 100, MidpointRounding.AwayFromZero);
            return (p >= 0 ? "+" : "−") + Math.Abs(p).ToString(System.Globalization.CultureInfo.InvariantCulture) + " %";
        }

        /// <summary>El mismo texto que <see cref="Percent"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.87).</summary>
        public static Core.Text.TextComposer AddPercent(Core.Text.TextComposer into, double value)
        {
            int p = (int)Math.Round(value * 100, MidpointRounding.AwayFromZero);
            return into.Add(p >= 0 ? '+' : '−').Add((long)Math.Abs(p), "0").Add(" %");
        }

        /// <summary>El mismo texto que <see cref="Text"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.87).</summary>
        public static Core.Text.TextComposer AddText(Core.Text.TextComposer into, WeatherDefinition d)
        {
            if (d == null) return into;
            bool any = false;
            for (int i = 0; i < d.Effects.Count; i++)
            {
                if (Math.Abs(d.Effects[i].Value) < 1e-9) continue;
                if (any) into.Add(", ");
                any = true;
                AddPercent(AddLabel(into, d.Effects[i].Stat).Add(' '), d.Effects[i].Value);
            }

            return into;
        }

        /// <summary>Efectos de un estado en una línea ("VELOCIDAD EN RUTA −15 %, RIESGO EN RUTA +30 %"); vacía si no tiene.</summary>
        public static string Text(WeatherDefinition d)
        {
            if (d == null) return string.Empty;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < d.Effects.Count; i++)
            {
                if (Math.Abs(d.Effects[i].Value) < 1e-9) continue;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(Label(d.Effects[i].Stat)).Append(' ').Append(Percent(d.Effects[i].Value));
            }

            return sb.ToString();
        }
    }
}
