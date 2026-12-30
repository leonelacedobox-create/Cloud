using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Persistence;

namespace Retaguardia.Core.Stats
{
    /// <summary>
    /// Contadores acumulados de campaña por clave ("cal.nights", "ind.produced.box.762",
    /// "log.delivered.kg"...). Alimentan condiciones de autorización, estadísticas y registros.
    /// Persistentes y parte de la huella de estado.
    /// </summary>
    public sealed class CampaignCounters : ISaveParticipant, IStateHashContributor
    {
        private readonly SortedDictionary<string, double> _values = new SortedDictionary<string, double>(StringComparer.Ordinal);

        public int Count => _values.Count;

        /// <summary>
        /// Cuenta cada escritura (0.0.71). La firman los paneles que leen contadores, para no recomponer sin
        /// cambios. No entra en la huella ni en el guardado.
        /// </summary>
        public long Revision { get; private set; }

        public IReadOnlyDictionary<string, double> Values => _values;

        public double Get(string key)
        {
            double value;
            return key != null && _values.TryGetValue(key, out value) ? value : 0;
        }

        public double Add(string key, double delta)
        {
            if (string.IsNullOrEmpty(key)) throw new ArgumentException("Clave vacía.", nameof(key));
            double value = SafeNumber.SaturatingAdd(Get(key), SafeNumber.Sanitize(delta));
            _values[key] = value;
            Revision++;
            return value;
        }

        public double Increment(string key) => Add(key, 1);

        /// <summary>Registra un máximo histórico (récords).</summary>
        public double Max(string key, double candidate)
        {
            double current;
            if (!_values.TryGetValue(key, out current) || candidate > current)
            {
                _values[key] = SafeNumber.Sanitize(candidate);
                Revision++;
            }

            return _values[key];
        }

        public void Set(string key, double value)
        {
            _values[key] = SafeNumber.Sanitize(value);
            Revision++;
        }

        public void Clear()
        {
            _values.Clear();
            Revision++;
        }

        public string SaveKey => "core.counters";

        public JsonObject CaptureState()
        {
            var values = new JsonObject();
            foreach (KeyValuePair<string, double> pair in _values)
            {
                values.Set(pair.Key, pair.Value);
            }

            return new JsonObject().Set("values", values);
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            _values.Clear();
            JsonObject values = state.GetObject("values");
            foreach (string key in values.Keys)
            {
                _values[key] = SafeNumber.Sanitize(values.GetDouble(key));
            }

            Revision++;
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(_values.Count);
            foreach (KeyValuePair<string, double> pair in _values)
            {
                hasher.Add(pair.Key).Add(pair.Value);
            }
        }
    }
}
