using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Diagnostics;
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
    public sealed class CampaignCounters : ISaveParticipant, IStateHashContributor, IIntegrityParticipant
    {
        private readonly SortedDictionary<string, double> _values = new SortedDictionary<string, double>(StringComparer.Ordinal);

        // Claves en orden de alta, para la inspección horaria (0.0.89): recorrer el diccionario ordenado asigna su pila en
        // cada pasada; la lista se mantiene al dar de alta cada clave y no asigna al recorrerla.
        private readonly List<string> _keys = new List<string>();

        public int Count => _values.Count;

        public IReadOnlyDictionary<string, double> Values => _values;

        public double Get(string key)
        {
            double value;
            return key != null && _values.TryGetValue(key, out value) ? value : 0;
        }

        public double Add(string key, double delta)
        {
            if (string.IsNullOrEmpty(key)) throw new ArgumentException("Clave vacía.", nameof(key));
            bool known = _values.TryGetValue(key, out double current);
            double value = SafeNumber.SaturatingAdd(current, SafeNumber.Sanitize(delta));
            _values[key] = value;
            if (!known) _keys.Add(key);
            return value;
        }

        public double Increment(string key) => Add(key, 1);

        /// <summary>Registra un máximo histórico (récords).</summary>
        public double Max(string key, double candidate)
        {
            double current;
            bool known = _values.TryGetValue(key, out current);
            if (!known || candidate > current)
            {
                _values[key] = SafeNumber.Sanitize(candidate);
                if (!known) _keys.Add(key);
            }

            return _values[key];
        }

        public void Set(string key, double value)
        {
            if (!_values.ContainsKey(key)) _keys.Add(key);
            _values[key] = SafeNumber.Sanitize(value);
        }

        public void Clear()
        {
            _values.Clear();
            _keys.Clear();
        }

        public string SaveKey => "core.counters";

        public string IntegrityKey => "core.counters";

        /// <summary>Inspección (0.0.89): todo contador de campaña es un acumulado finito y no negativo.</summary>
        public void Inspect(IntegrityInspection inspection)
        {
            for (int i = 0; i < _keys.Count; i++)
            {
                string key = _keys[i];
                inspection.NonNegative(key, _values.TryGetValue(key, out double value) ? value : 0);
            }
        }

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
            _keys.Clear();
            JsonObject values = state.GetObject("values");
            foreach (string key in values.Keys)
            {
                if (!_values.ContainsKey(key)) _keys.Add(key);
                _values[key] = SafeNumber.Sanitize(values.GetDouble(key));
            }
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
