using System;
using System.Collections.Generic;
using Retaguardia.Core.Diagnostics;

namespace Retaguardia.Core.Systems
{
    /// <summary>
    /// Registro de servicios de dominio (estados de módulo, catálogos, modificadores) por tipo.
    /// Los módulos registran sus estados durante la instalación; subsistemas, órdenes y
    /// presentación los resuelven por tipo sin referencias cruzadas entre módulos.
    /// </summary>
    public sealed class ServiceRegistry
    {
        private readonly Dictionary<Type, object> _services = new Dictionary<Type, object>();
        private readonly List<object> _ordered = new List<object>();

        public int Count => _ordered.Count;

        /// <summary>Servicios en orden de registro (determinista).</summary>
        public IReadOnlyList<object> All => _ordered;

        public T Register<T>(T service) where T : class
        {
            Guard.NotNull(service, nameof(service));
            if (_services.ContainsKey(typeof(T)))
            {
                throw new InvalidOperationException("Servicio ya registrado: " + typeof(T).Name + ".");
            }

            _services.Add(typeof(T), service);
            _ordered.Add(service);
            return service;
        }

        /// <summary>
        /// Publica un servicio ya registrado bajo otro tipo (normalmente un contrato de Core).
        /// No duplica el servicio en <see cref="All"/>: no se guarda ni se resume dos veces.
        /// </summary>
        public TAlias Alias<TAlias>(TAlias service) where TAlias : class
        {
            Guard.NotNull(service, nameof(service));
            if (!_ordered.Contains(service))
            {
                throw new InvalidOperationException("El alias " + typeof(TAlias).Name + " exige un servicio ya registrado.");
            }

            if (_services.ContainsKey(typeof(TAlias)))
            {
                throw new InvalidOperationException("Servicio ya registrado: " + typeof(TAlias).Name + ".");
            }

            _services.Add(typeof(TAlias), service);
            return service;
        }

        public T Get<T>() where T : class
        {
            object service;
            if (!_services.TryGetValue(typeof(T), out service))
            {
                throw new KeyNotFoundException("Servicio no registrado: " + typeof(T).Name + ".");
            }

            return (T)service;
        }

        public bool TryGet<T>(out T service) where T : class
        {
            object value;
            if (_services.TryGetValue(typeof(T), out value))
            {
                service = (T)value;
                return true;
            }

            service = null;
            return false;
        }

        public bool Contains<T>() where T : class
        {
            return _services.ContainsKey(typeof(T));
        }
    }
}
