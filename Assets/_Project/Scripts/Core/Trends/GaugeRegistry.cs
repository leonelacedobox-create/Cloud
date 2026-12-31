using System;
using System.Collections.Generic;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Stats;

namespace Retaguardia.Core.Trends
{
    /// <summary>
    /// Registro de indicadores (0.0.74): lecturas instantáneas de magnitudes de la partida con una clave estable, para
    /// el registrador de tendencias. Cada módulo registra los suyos al instalarse (integridad del perímetro, convoyes en
    /// ruta, carga de la red eléctrica…) y las familias con argumento (<c>stock:res.fuel</c>, <c>counter:prod.rounds</c>). Solo valen magnitudes que se
    /// guardan con la partida o se derivan de ellas: un indicador que cambie al cargar rompería la huella de la gemela.
    /// Leer un indicador no asigna memoria ni cambia la partida. Un indicador puede devolver NaN cuando la magnitud no
    /// existe todavía (frente sin enlazar): el registrador lo anota como hueco.
    /// </summary>
    public sealed class GaugeRegistry
    {
        /// <summary>Contador de campaña acumulado (<see cref="CampaignCounters"/>).</summary>
        public const string CounterPrefix = "counter:";

        private readonly Dictionary<string, Func<double>> _gauges = new Dictionary<string, Func<double>>(StringComparer.Ordinal);
        private readonly List<string> _keys = new List<string>();
        private readonly List<string> _prefixes = new List<string>();
        private readonly List<Func<string, Func<double>>> _families = new List<Func<string, Func<double>>>();

        /// <summary>Indicadores con clave fija, en orden de registro.</summary>
        public IReadOnlyList<string> Keys => _keys;

        /// <summary>Prefijos de las familias con argumento, en orden de registro.</summary>
        public IReadOnlyList<string> Families => _prefixes;

        /// <summary>Registra un indicador de clave fija. Una clave repetida es un error de composición.</summary>
        public void Register(string key, Func<double> read)
        {
            Guard.NotNullOrWhiteSpace(key, nameof(key));
            Guard.NotNull(read, nameof(read));
            if (key.IndexOf(':') >= 0) throw new ArgumentException("La clave de un indicador fijo no lleva ':' (reservado a las familias): " + key, nameof(key));
            if (_gauges.ContainsKey(key)) throw new InvalidOperationException("Indicador repetido: " + key);
            _gauges.Add(key, read);
            _keys.Add(key);
        }

        /// <summary>
        /// Registra una familia de indicadores con argumento: <paramref name="resolve"/> recibe lo que sigue al prefijo y
        /// devuelve la lectura, o null si el argumento no designa nada.
        /// </summary>
        public void RegisterFamily(string prefix, Func<string, Func<double>> resolve)
        {
            Guard.NotNullOrWhiteSpace(prefix, nameof(prefix));
            Guard.NotNull(resolve, nameof(resolve));
            if (prefix[prefix.Length - 1] != ':') throw new ArgumentException("El prefijo de una familia termina en ':': " + prefix, nameof(prefix));
            if (_prefixes.Contains(prefix)) throw new InvalidOperationException("Familia de indicadores repetida: " + prefix);
            _prefixes.Add(prefix);
            _families.Add(resolve);
        }

        public bool Has(string key) => TryResolve(key, out Func<double> _);

        /// <summary>Lectura de <paramref name="key"/>: indicador fijo o miembro de una familia.</summary>
        public bool TryResolve(string key, out Func<double> read)
        {
            read = null;
            if (string.IsNullOrEmpty(key)) return false;
            if (_gauges.TryGetValue(key, out read)) return true;
            for (int i = 0; i < _prefixes.Count; i++)
            {
                string p = _prefixes[i];
                if (key.Length <= p.Length || !key.StartsWith(p, StringComparison.Ordinal)) continue;
                read = _families[i](key.Substring(p.Length));
                return read != null;
            }

            return false;
        }

        /// <summary>Lee un indicador una vez (NaN si no existe). Para lecturas repetidas, resuélvalo con <see cref="TryResolve"/>.</summary>
        public double Read(string key) => TryResolve(key, out Func<double> read) ? read() : double.NaN;

        /// <summary>
        /// Familia del núcleo: contadores de campaña, que viajan con la partida guardada. Las estadísticas del registro de
        /// radio no se guardan (solo los últimos partes), así que no sirven de indicador: tras cargar darían otro ritmo.
        /// </summary>
        internal void RegisterCore(CampaignCounters counters)
        {
            RegisterFamily(CounterPrefix, key => () => counters.Get(key));
        }
    }
}
