using System;
using System.Collections.Generic;

namespace Retaguardia.Core.Stats
{
    /// <summary>
    /// Registro de los contadores que una vista lee mientras compone (0.0.74), con el valor que leyó. Abierto con
    /// <see cref="CampaignCounters.BeginReads"/>, cada consulta de una clave la anota. Cerrado con
    /// <see cref="CampaignCounters.EndReads"/>, <see cref="CampaignCounters.ChangedSince"/> dice si alguna clave
    /// leída vale otra cosa. Así la junta de recompensas no recompone porque los grupos electrógenos sumen gasóleo
    /// quemado. No entra en la huella ni en el guardado.
    /// </summary>
    /// <remarks>
    /// Quien recorre todos los contadores (<see cref="CampaignCounters.Values"/> o <see cref="CampaignCounters.Count"/>)
    /// los lee todos: la lectura cuenta entonces cualquier escritura.
    /// </remarks>
    public sealed class CounterReads
    {
        private readonly Dictionary<string, double> _values = new Dictionary<string, double>(StringComparer.Ordinal);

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

        internal void Clear()
        {
            _values.Clear();
            All = false;
        }

        internal void Mark(string key, double value)
        {
            if (!_values.ContainsKey(key)) _values.Add(key, value);
        }
    }
}
