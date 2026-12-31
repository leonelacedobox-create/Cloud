using System;
using System.Collections.Generic;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>Coherencia de weather.json (0.0.81): estados del tiempo, pasos entre ellos y efectos.</summary>
    internal static class WeatherValidator
    {
        public const int MinStates = 3;

        public const int MaxStates = 12;

        public const int MaxName = 24;

        public const int MaxAbbreviation = 5;

        public const int MaxSummary = 60;

        public const int MaxDescription = 240;

        public const double MinHours = 0.5;

        public const double MaxHours = 48;

        public const double MinEffect = -0.6;

        public const double MaxEffect = 2.0;

        /// <summary>Estadísticas que el tiempo puede tocar: todas las lee ya algún subsistema por minuto.</summary>
        public static readonly string[] Stats =
        {
            StatKeys.LogisticsSpeed, StatKeys.TrackSpeed, StatKeys.LogisticsRisk, StatKeys.LogisticsBreakdown, StatKeys.LogisticsFuelUse,
            StatKeys.AirThreat, StatKeys.AirScatter, StatKeys.RadioRange, StatKeys.CombatWatch, StatKeys.FortificationDecay,
        };

        public static void Validate(CatalogReader r, List<WeatherDefinition> list)
        {
            if (list.Count == 0) return;
            if (list.Count < MinStates || list.Count > MaxStates) r.Error("weather.json: entre " + MinStates + " y " + MaxStates + " estados del tiempo.");
            var byId = new Dictionary<string, WeatherDefinition>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.Ordinal);
            var abbreviations = new HashSet<string>(StringComparer.Ordinal);
            int initial = 0;
            foreach (WeatherDefinition d in list) byId[d.Id] = d;
            for (int i = 0; i < list.Count; i++)
            {
                WeatherDefinition d = list[i];
                string at = "weather.json [" + d.Id + "]: ";
                if (d.Name.Length > MaxName) r.Error(at + "nombre de más de " + MaxName + " caracteres.");
                if (!names.Add(d.Name)) r.Error(at + "nombre repetido '" + d.Name + "'.");
                if (d.Abbreviation.Length > MaxAbbreviation) r.Error(at + "abreviatura de más de " + MaxAbbreviation + " caracteres.");
                if (!abbreviations.Add(d.Abbreviation)) r.Error(at + "abreviatura repetida '" + d.Abbreviation + "'.");
                if (d.Summary.Length == 0) r.Error(at + "falta la consecuencia principal ('summary').");
                if (d.Summary.Length > MaxSummary) r.Error(at + "consecuencia principal de más de " + MaxSummary + " caracteres.");
                if (d.Description.Length == 0) r.Error(at + "falta la descripción.");
                if (d.Description.Length > MaxDescription) r.Error(at + "descripción de más de " + MaxDescription + " caracteres.");
                if (d.MinHours < MinHours || d.MaxHours > MaxHours || d.MinHours > d.MaxHours)
                    r.Error(at + "duración fuera de reglamento (de " + MinHours + " a " + MaxHours + " h, la mínima no mayor que la máxima).");
                if (d.Visual == WeatherVisual.Clear && d.Severity > 0) r.Error(at + "un cielo despejado no lleva gravedad.");
                if (d.Grounded && d.Severity < 2) r.Error(at + "solo un estado serio o grave suspende los vuelos.");
                if (d.Initial)
                {
                    initial++;
                    if (d.Severity > 0) r.Error(at + "la campaña abre con un estado sin gravedad.");
                    if (d.Onset.Count > 0) r.Error(at + "el estado inicial no lleva fases de comienzo.");
                }

                Effects(r, at, d);
                Next(r, at, d, byId);
            }

            if (initial != 1) r.Error("weather.json: un estado inicial y solo uno ('initial': true).");
            Reachability(r, list, byId);
        }

        private static void Effects(CatalogReader r, string at, WeatherDefinition d)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            bool adverse = false;
            for (int k = 0; k < d.Effects.Count; k++)
            {
                StatModifier m = d.Effects[k];
                if (Array.IndexOf(Stats, m.Stat) < 0) r.Error(at + "el tiempo no actúa sobre '" + m.Stat + "'.");
                if (m.Kind != ModifierKind.Percent) r.Error(at + "los efectos del tiempo son porcentajes ('" + m.Stat + "').");
                if (m.Value < MinEffect || m.Value > MaxEffect) r.Error(at + "efecto sobre '" + m.Stat + "' fuera de reglamento (de −60 % a +200 %).");
                if (!seen.Add(m.Stat)) r.Error(at + "efecto repetido sobre '" + m.Stat + "'.");
                if (Math.Abs(m.Value) > 1e-9) adverse = true;
            }

            if (d.Severity > 0 && !adverse && !d.Grounded) r.Error(at + "un estado con gravedad debe tener algún efecto.");
        }

        private static void Next(CatalogReader r, string at, WeatherDefinition d, Dictionary<string, WeatherDefinition> byId)
        {
            if (d.Next.Count == 0)
            {
                r.Error(at + "sin estados siguientes.");
                return;
            }

            var targets = new HashSet<string>(StringComparer.Ordinal);
            var covered = new HashSet<DayPhase>();
            for (int k = 0; k < d.Next.Count; k++)
            {
                WeatherTransition t = d.Next[k];
                if (!targets.Add(t.TargetId)) r.Error(at + "estado siguiente repetido '" + t.TargetId + "'.");
                if (t.TargetId == d.Id) r.Error(at + "un estado no se sigue a sí mismo.");
                if (t.Weight <= 0) r.Error(at + "peso no positivo hacia '" + t.TargetId + "'.");
                WeatherDefinition target;
                if (!byId.TryGetValue(t.TargetId, out target))
                {
                    r.Error(at + "estado siguiente desconocido '" + t.TargetId + "'.");
                    continue;
                }

                for (int p = 0; p <= (int)DayPhase.Night; p++)
                {
                    if (target.AllowsOnset((DayPhase)p)) covered.Add((DayPhase)p);
                }
            }

            for (int p = 0; p <= (int)DayPhase.Night; p++)
            {
                if (!covered.Contains((DayPhase)p)) r.Error(at + "sin estado siguiente posible en la fase " + ((DayPhase)p).ToLabel() + ".");
            }
        }

        /// <summary>Todo estado se alcanza desde el inicial y todo estado puede volver a él: el tiempo no se queda encerrado.</summary>
        private static void Reachability(CatalogReader r, List<WeatherDefinition> list, Dictionary<string, WeatherDefinition> byId)
        {
            WeatherDefinition start = null;
            for (int i = 0; i < list.Count; i++) if (list[i].Initial) start = list[i];
            if (start == null) return;
            var forward = Reach(start.Id, byId);
            for (int i = 0; i < list.Count; i++)
            {
                WeatherDefinition d = list[i];
                if (!forward.Contains(d.Id)) r.Error("weather.json [" + d.Id + "]: no se alcanza desde el estado inicial.");
                else if (!Reach(d.Id, byId).Contains(start.Id)) r.Error("weather.json [" + d.Id + "]: no vuelve nunca al estado inicial.");
            }
        }

        private static HashSet<string> Reach(string from, Dictionary<string, WeatherDefinition> byId)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal) { from };
            var queue = new Queue<string>();
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                WeatherDefinition d;
                if (!byId.TryGetValue(queue.Dequeue(), out d)) continue;
                for (int k = 0; k < d.Next.Count; k++)
                {
                    if (byId.ContainsKey(d.Next[k].TargetId) && seen.Add(d.Next[k].TargetId)) queue.Enqueue(d.Next[k].TargetId);
                }
            }

            return seen;
        }
    }
}
