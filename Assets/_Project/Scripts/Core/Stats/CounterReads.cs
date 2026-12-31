using System;
using System.Collections.Generic;

namespace Retaguardia.Core.Stats
{
    /// <summary>
    /// Registro de los contadores que una vista lee mientras compone (0.0.86), con el valor que leyó. Abierto con
    /// <see cref="CampaignCounters.BeginReads"/>, cada consulta de una clave la anota. Cerrado con
    /// <see cref="CampaignCounters.EndReads"/>, <see cref="CampaignCounters.ChangedSince"/> dice si alguna clave
    /// leída vale otra cosa. Así la junta de recompensas no recompone porque los grupos electrógenos sumen gasóleo
    /// quemado. No entra en la huella ni en el guardado.
    /// </summary>
    /// <remarks>
    /// Quien recorre todos los contadores (<see cref="CampaignCounters.Values"/> o <see cref="CampaignCounters.Count"/>)
    /// los lee todos: la lectura cuenta entonces cualquier escritura.
    /// <para>
    /// Leer una clave con tope (<see cref="CampaignCounters.UpTo"/>) anota la clave, el tope y lo que dio, no su valor:
    /// solo cuenta que el contador, como mucho el tope, dé otro resultado. Si la clave se leyó además por su valor,
    /// cuenta cualquier cambio.
    /// </para>
    /// </remarks>
    public sealed class CounterReads
    {
        private readonly Dictionary<string, double> _values = new Dictionary<string, double>(StringComparer.Ordinal);
        private string[] _capKeys = new string[4];
        private double[] _caps = new double[4];
        private double[] _capResults = new double[4];
        private int _capCount;

        internal CounterReads Outer;
        internal CampaignCounters Open;

        /// <summary>Contadores de la última lectura cerrada (null si no hubo).</summary>
        public CampaignCounters Source { get; internal set; }

        /// <summary>Revisión de <see cref="Source"/> al cerrar la lectura.</summary>
        public long Revision { get; internal set; }

        /// <summary>Verdadero si la lectura recorrió todos los contadores.</summary>
        public bool All { get; internal set; }

        /// <summary>Claves leídas, con el valor que tenían.</summary>
        public IReadOnlyDictionary<string, double> Values => _values;

        /// <summary>Lo mismo, para recorrerlo sin asignar (el enumerador de la interfaz se encajona).</summary>
        internal Dictionary<string, double> Map => _values;

        /// <summary>Lecturas con tope (<see cref="CampaignCounters.UpTo"/>), cada clave y tope una vez.</summary>
        public int CapCount => _capCount;

        /// <summary>Clave de la lectura con tope <paramref name="index"/>.</summary>
        public string CapKey(int index) => _capKeys[index];

        /// <summary>Tope de la lectura <paramref name="index"/>.</summary>
        public double Cap(int index) => _caps[index];

        /// <summary>Lo que dio la lectura <paramref name="index"/>: el contador, como mucho su tope.</summary>
        public double CapResult(int index) => _capResults[index];

        internal void Clear()
        {
            _values.Clear();
            All = false;
            _capCount = 0;
        }

        internal void Mark(string key, double value)
        {
            if (!_values.ContainsKey(key)) _values.Add(key, value);
        }

        internal void MarkUpTo(string key, double cap, double result)
        {
            long bits = BitConverter.DoubleToInt64Bits(cap);
            for (int k = 0; k < _capCount; k++)
            {
                if (string.Equals(_capKeys[k], key, StringComparison.Ordinal) && BitConverter.DoubleToInt64Bits(_caps[k]) == bits) return;
            }

            if (_capCount == _capKeys.Length)
            {
                int size = _capCount * 2;
                Array.Resize(ref _capKeys, size);
                Array.Resize(ref _caps, size);
                Array.Resize(ref _capResults, size);
            }

            _capKeys[_capCount] = key;
            _caps[_capCount] = cap;
            _capResults[_capCount] = result;
            _capCount++;
        }
    }
}
