using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Numerics;

namespace Retaguardia.Core.Modifiers
{
    /// <summary>Forma en que un modificador altera una estadística.</summary>
    public enum ModifierKind
    {
        /// <summary>Suma al valor base antes de porcentajes.</summary>
        Add = 0,

        /// <summary>Porcentaje acumulativo aditivo: 0.25 = +25 %. Se suman entre sí.</summary>
        Percent = 1,

        /// <summary>Factor multiplicativo independiente: 0.9 = −10 % compuesto.</summary>
        Multiply = 2,
    }

    /// <summary>Modificador de estadística identificado por clave (p. ej. "storage.cap.bulk").</summary>
    public readonly struct StatModifier
    {
        public StatModifier(string stat, ModifierKind kind, double value)
        {
            Stat = Guard.NotNullOrWhiteSpace(stat, nameof(stat));
            if (!SafeNumber.IsUsable(value)) throw new ArgumentOutOfRangeException(nameof(value));
            if (kind == ModifierKind.Multiply && value < 0) throw new ArgumentOutOfRangeException(nameof(value), "Factor negativo.");
            Kind = kind;
            Value = value;
        }

        public string Stat { get; }

        public ModifierKind Kind { get; }

        public double Value { get; }

        public StatModifier Scaled(double factor)
        {
            if (Kind == ModifierKind.Multiply)
            {
                return new StatModifier(Stat, Kind, Math.Pow(Value, factor));
            }

            return new StatModifier(Stat, Kind, Value * factor);
        }

        public string Describe()
        {
            switch (Kind)
            {
                case ModifierKind.Add:
                    return Stat + " " + (Value >= 0 ? "+" : string.Empty) + Value.ToString("0.##", CultureInfo.InvariantCulture);
                case ModifierKind.Percent:
                    return Stat + " " + (Value >= 0 ? "+" : string.Empty) + (Value * 100).ToString("0.#", CultureInfo.InvariantCulture) + " %";
                default:
                    return Stat + " x" + Value.ToString("0.###", CultureInfo.InvariantCulture);
            }
        }
    }

    /// <summary>
    /// Registro central de modificadores agrupados por fuente (mejora, doctrina, sector,
    /// orden ejecutiva...). Valor final = (base + Σadd) × (1 + Σpct) × Πmul, saneado.
    /// Cada fuente reemplaza sus modificadores completos: aplicar es idempotente.
    /// </summary>
    public sealed class ModifierRegistry : IStateHashContributor, IIntegrityParticipant
    {
        private readonly SortedDictionary<string, StatModifier[]> _bySource =
            new SortedDictionary<string, StatModifier[]>(StringComparer.Ordinal);

        // Las mismas fuentes en el orden del diccionario (ordinal), para sumarlas e inspeccionarlas sin enumerar el árbol,
        // que asigna su pila de recorrido en cada enumeración (0.0.95).
        private readonly List<string> _orderedKeys = new List<string>();
        private readonly List<StatModifier[]> _ordered = new List<StatModifier[]>();

        private readonly Dictionary<string, Aggregate> _cache = new Dictionary<string, Aggregate>(StringComparer.Ordinal);
        private long _cacheRevision = -1;

        /// <summary>Se incrementa con cada cambio; los sistemas lo comparan para recalcular.</summary>
        public long Revision { get; private set; }

        public int SourceCount => _bySource.Count;

        public IEnumerable<string> Sources => _bySource.Keys;

        /// <summary>Techo de cordura de un factor agregado: por encima, un modificador se acumula sin control.</summary>
        public const double SaneFactor = 100;

        public string IntegrityKey => "core.modifiers";

        private readonly HashSet<string> _inspected = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// Inspección (0.0.89): cada modificador en vigor es un número utilizable y el factor agregado de su estadística es finito,
        /// no negativo y no mayor que <see cref="SaneFactor"/> (sin acumulación descontrolada de efectos).
        /// </summary>
        public void Inspect(IntegrityInspection inspection)
        {
            _inspected.Clear();
            for (int s = 0; s < _orderedKeys.Count; s++)
            {
                string source = _orderedKeys[s];
                StatModifier[] list = _ordered[s];
                for (int i = 0; i < list.Length; i++)
                {
                    StatModifier m = list[i];
                    inspection.Finite(new IntegrityLabel(source, m.Stat), m.Value);
                    if (!_inspected.Add(m.Stat)) continue;
                    inspection.Within(new IntegrityLabel(m.Stat, "FACTOR"), Factor(m.Stat), 0, SaneFactor);
                    inspection.Finite(new IntegrityLabel(m.Stat, "ADITIVO"), AdditiveOf(m.Stat));
                }
            }
        }

        /// <summary>Copia en <paramref name="into"/> (vaciada antes) las fuentes en vigor, en orden ordinal, sin asignar memoria.</summary>
        public void CopySourcesTo(List<string> into)
        {
            Guard.NotNull(into, nameof(into));
            into.Clear();
            // Por la lista ordenada: enumerar el diccionario asignaría su pila de recorrido (0.0.95).
            for (int i = 0; i < _orderedKeys.Count; i++) into.Add(_orderedKeys[i]);
        }

        public void SetSource(string sourceId, IReadOnlyList<StatModifier> modifiers)
        {
            Guard.NotNullOrWhiteSpace(sourceId, nameof(sourceId));
            if (modifiers == null || modifiers.Count == 0)
            {
                ClearSource(sourceId);
                return;
            }

            // Sin cambios no hay copia (0.0.95): muchas fuentes se vuelven a aplicar cada minuto.
            StatModifier[] existing;
            if (_bySource.TryGetValue(sourceId, out existing) && SameModifiers(existing, modifiers))
            {
                return;
            }

            var copy = new StatModifier[modifiers.Count];
            for (int i = 0; i < copy.Length; i++)
            {
                copy[i] = modifiers[i];
            }

            _bySource[sourceId] = copy;
            Store(sourceId, copy);
            Revision++;
        }

        public bool ClearSource(string sourceId)
        {
            if (sourceId != null && _bySource.Remove(sourceId))
            {
                Forget(sourceId);
                Revision++;
                return true;
            }

            return false;
        }

        /// <summary>Elimina todas las fuentes cuyo identificador empieza por el prefijo dado.</summary>
        public int ClearSourcesWithPrefix(string prefix)
        {
            int removed = 0;
            for (int i = _orderedKeys.Count - 1; i >= 0; i--)
            {
                string key = _orderedKeys[i];
                if (!key.StartsWith(prefix, StringComparison.Ordinal)) continue;
                _bySource.Remove(key);
                _orderedKeys.RemoveAt(i);
                _ordered.RemoveAt(i);
                removed++;
            }

            if (removed > 0) Revision++;
            return removed;
        }

        public bool HasSource(string sourceId) => sourceId != null && _bySource.ContainsKey(sourceId);

        public IReadOnlyList<StatModifier> GetSource(string sourceId)
        {
            StatModifier[] list;
            return sourceId != null && _bySource.TryGetValue(sourceId, out list) ? list : (IReadOnlyList<StatModifier>)Array.Empty<StatModifier>();
        }

        public double Apply(string stat, double baseValue)
        {
            Aggregate a = Get(stat);
            double result = (baseValue + a.Add) * Math.Max(0, 1 + a.Percent) * a.Product;
            return SafeNumber.Sanitize(result);
        }

        /// <summary>Factor relativo sin componente aditiva: (1 + Σpct) × Πmul.</summary>
        public double Factor(string stat)
        {
            Aggregate a = Get(stat);
            return SafeNumber.Sanitize(Math.Max(0, 1 + a.Percent) * a.Product);
        }

        public double AdditiveOf(string stat) => Get(stat).Add;

        public double PercentOf(string stat) => Get(stat).Percent;

        public double ProductOf(string stat) => Get(stat).Product;

        public bool Affects(string stat)
        {
            Aggregate a = Get(stat);
            return a.Count > 0;
        }

        /// <summary>Desglose legible de las fuentes que afectan a la estadística.</summary>
        public string Describe(string stat)
        {
            var sb = new StringBuilder();
            foreach (KeyValuePair<string, StatModifier[]> pair in _bySource)
            {
                for (int i = 0; i < pair.Value.Length; i++)
                {
                    if (!string.Equals(pair.Value[i].Stat, stat, StringComparison.Ordinal)) continue;
                    if (sb.Length > 0) sb.Append("; ");
                    sb.Append(pair.Key).Append(": ").Append(pair.Value[i].Describe());
                }
            }

            return sb.Length == 0 ? "SIN MODIFICADORES" : sb.ToString();
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(_bySource.Count);
            foreach (KeyValuePair<string, StatModifier[]> pair in _bySource)
            {
                hasher.Add(pair.Key).Add(pair.Value.Length);
                for (int i = 0; i < pair.Value.Length; i++)
                {
                    hasher.Add(pair.Value[i].Stat).Add((int)pair.Value[i].Kind).Add(pair.Value[i].Value);
                }
            }
        }

        private Aggregate Get(string stat)
        {
            if (_cacheRevision != Revision)
            {
                _cache.Clear();
                _cacheRevision = Revision;
            }

            Aggregate aggregate;
            if (_cache.TryGetValue(stat, out aggregate))
            {
                return aggregate;
            }

            aggregate = new Aggregate { Product = 1 };
            for (int s = 0; s < _ordered.Count; s++)
            {
                StatModifier[] list = _ordered[s];
                for (int i = 0; i < list.Length; i++)
                {
                    if (!string.Equals(list[i].Stat, stat, StringComparison.Ordinal)) continue;
                    aggregate.Count++;
                    switch (list[i].Kind)
                    {
                        case ModifierKind.Add: aggregate.Add += list[i].Value; break;
                        case ModifierKind.Percent: aggregate.Percent += list[i].Value; break;
                        default: aggregate.Product *= list[i].Value; break;
                    }
                }
            }

            _cache[stat] = aggregate;
            return aggregate;
        }

        private void Store(string sourceId, StatModifier[] list)
        {
            int at = _orderedKeys.BinarySearch(sourceId, StringComparer.Ordinal);
            if (at >= 0)
            {
                _ordered[at] = list;
                return;
            }

            at = ~at;
            _orderedKeys.Insert(at, sourceId);
            _ordered.Insert(at, list);
        }

        private void Forget(string sourceId)
        {
            int at = _orderedKeys.BinarySearch(sourceId, StringComparer.Ordinal);
            if (at < 0) return;
            _orderedKeys.RemoveAt(at);
            _ordered.RemoveAt(at);
        }

        private static bool SameModifiers(StatModifier[] a, IReadOnlyList<StatModifier> b)
        {
            if (a.Length != b.Count) return false;
            for (int i = 0; i < a.Length; i++)
            {
                StatModifier m = b[i];
                if (!string.Equals(a[i].Stat, m.Stat, StringComparison.Ordinal) || a[i].Kind != m.Kind || a[i].Value != m.Value)
                {
                    return false;
                }
            }

            return true;
        }

        private struct Aggregate
        {
            public double Add;
            public double Percent;
            public double Product;
            public int Count;
        }
    }
}
