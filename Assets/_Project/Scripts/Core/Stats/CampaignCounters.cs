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
        private CounterReads _reads;

        // Claves en orden de alta, para la inspección horaria (0.0.89): recorrer el diccionario ordenado asigna su pila en
        // cada pasada; la lista se mantiene al dar de alta cada clave y no asigna al recorrerla.
        private readonly List<string> _keys = new List<string>();

        public int Count
        {
            get
            {
                if (_reads != null) MarkAll();
                return _values.Count;
            }
        }

        /// <summary>
        /// Cuenta cada escritura (0.0.91). La firman los paneles que leen contadores, para no recomponer sin
        /// cambios. No entra en la huella ni en el guardado.
        /// </summary>
        public long Revision { get; private set; }

        public IReadOnlyDictionary<string, double> Values
        {
            get
            {
                if (_reads != null) MarkAll();
                return _values;
            }
        }

        /// <summary>Verdadero mientras hay una lectura abierta (<see cref="BeginReads"/>).</summary>
        public bool Reading => _reads != null;

        public double Get(string key)
        {
            double value = Peek(key);
            if (_reads != null && key != null)
            {
                for (CounterReads r = _reads; r != null; r = r.Outer) r.Mark(key, value);
            }

            return value;
        }

        /// <summary>
        /// El contador, como mucho <paramref name="cap"/>: <c>Math.Min(valor, cap)</c> (0.0.91). Una lectura abierta anota
        /// la clave con el tope y lo que dio, no su valor: solo cuenta como cambio que dé otro resultado. Así una barra
        /// de pruebas ya completa no recompone porque el contador siga subiendo.
        /// </summary>
        public double UpTo(string key, double cap)
        {
            double result = Math.Min(Peek(key), cap);
            if (_reads != null && key != null)
            {
                for (CounterReads r = _reads; r != null; r = r.Outer) r.MarkUpTo(key, cap, result);
            }

            return result;
        }

        public double Add(string key, double delta)
        {
            if (string.IsNullOrEmpty(key)) throw new ArgumentException("Clave vacía.", nameof(key));
            bool known = _values.TryGetValue(key, out double current);
            double value = SafeNumber.SaturatingAdd(current, SafeNumber.Sanitize(delta));
            _values[key] = value;
            if (!known) _keys.Add(key);
            Revision++;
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
                Revision++;
            }

            return _values[key];
        }

        public void Set(string key, double value)
        {
            if (!_values.ContainsKey(key)) _keys.Add(key);
            _values[key] = SafeNumber.Sanitize(value);
            Revision++;
        }

        public void Clear()
        {
            _values.Clear();
            _keys.Clear();
            Revision++;
        }

        /// <summary>
        /// Abre una lectura (0.0.91): hasta <see cref="EndReads"/>, cada clave consultada queda anotada con su valor en
        /// <paramref name="reads"/> y en las lecturas abiertas antes. Se cierran en orden inverso.
        /// </summary>
        public void BeginReads(CounterReads reads)
        {
            if (reads == null) throw new ArgumentNullException(nameof(reads));
            if (reads.Open != null) throw new InvalidOperationException("La lectura ya está abierta.");
            reads.Clear();
            reads.Open = this;
            reads.Outer = _reads;
            _reads = reads;
        }

        /// <summary>Cierra la última lectura abierta y guarda la revisión con la que se leyó.</summary>
        public void EndReads(CounterReads reads)
        {
            if (reads == null) throw new ArgumentNullException(nameof(reads));
            if (!ReferenceEquals(_reads, reads)) throw new InvalidOperationException("Las lecturas se cierran en orden inverso.");
            _reads = reads.Outer;
            reads.Outer = null;
            reads.Open = null;
            reads.Source = this;
            reads.Revision = Revision;
        }

        /// <summary>
        /// Verdadero si alguna clave leída vale otra cosa desde que se cerró la lectura (o, si se leyeron todas, si
        /// hubo alguna escritura), si una lectura con tope da ahora otro resultado, o si la lectura no se hizo en estos
        /// contadores. No anota nada.
        /// </summary>
        public bool ChangedSince(CounterReads reads)
        {
            if (reads == null) throw new ArgumentNullException(nameof(reads));
            if (!ReferenceEquals(reads.Source, this)) return true;
            if (reads.All) return Revision != reads.Revision;
            foreach (KeyValuePair<string, double> pair in reads.Map)
            {
                if (BitConverter.DoubleToInt64Bits(Peek(pair.Key)) != BitConverter.DoubleToInt64Bits(pair.Value)) return true;
            }

            for (int k = 0; k < reads.CapCount; k++)
            {
                string key = reads.CapKey(k);
                if (reads.Map.ContainsKey(key)) continue;
                double now = Math.Min(Peek(key), reads.Cap(k));
                if (BitConverter.DoubleToInt64Bits(now) != BitConverter.DoubleToInt64Bits(reads.CapResult(k))) return true;
            }

            return false;
        }

        /// <summary>
        /// Anota en las lecturas abiertas las claves de una lectura anterior: un panel que no recompone dentro de otro
        /// sigue mostrando lo que leyó, y el de fuera depende de ello.
        /// </summary>
        public void Replay(CounterReads reads)
        {
            if (reads == null) throw new ArgumentNullException(nameof(reads));
            if (_reads == null || !ReferenceEquals(reads.Source, this)) return;
            if (reads.All)
            {
                MarkAll();
                return;
            }

            foreach (KeyValuePair<string, double> pair in reads.Map)
            {
                for (CounterReads r = _reads; r != null; r = r.Outer) r.Mark(pair.Key, pair.Value);
            }

            for (int k = 0; k < reads.CapCount; k++)
            {
                for (CounterReads r = _reads; r != null; r = r.Outer) r.MarkUpTo(reads.CapKey(k), reads.Cap(k), reads.CapResult(k));
            }
        }

        private double Peek(string key)
        {
            double value;
            return key != null && _values.TryGetValue(key, out value) ? value : 0;
        }

        private void MarkAll()
        {
            for (CounterReads r = _reads; r != null; r = r.Outer) r.All = true;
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
