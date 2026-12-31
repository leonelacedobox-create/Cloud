using System;
using System.Collections.Generic;
using System.Diagnostics;
using Retaguardia.Core.Diagnostics;

namespace Retaguardia.Core.Systems
{
    /// <summary>Métricas de coste por subsistema (milisegundos de CPU por ciclo).</summary>
    public struct SystemTiming
    {
        public string Id;
        public double LastMs;
        public double AverageMs;
        public double MaxMs;
        public long Samples;

        /// <summary>Memoria asignada acumulada (bytes) si hay sonda de asignaciones.</summary>
        public long AllocatedBytes;

        /// <summary>Mayor asignación de un solo ciclo (bytes) si hay sonda de asignaciones (0.0.79).</summary>
        public long MaxAllocatedBytes;

        /// <summary>Ciclo de la mayor asignación (0.0.79).</summary>
        public long MaxAllocatedTick;

        /// <summary>Ciclos en que el subsistema asignó memoria (0.0.79).</summary>
        public long AllocatingSamples;
    }

    /// <summary>
    /// Registro y planificador de subsistemas. Ordena por (fase, orden, id), inicializa,
    /// ejecuta cada ciclo y detiene en orden inverso. Envuelve cualquier excepción de un
    /// subsistema en <see cref="SimulationFaultException"/> con su identificación.
    /// </summary>
    public sealed class SystemScheduler
    {
        private const double AverageSmoothing = 0.05;

        private readonly List<ISimulationSystem> _systems = new List<ISimulationSystem>();
        private readonly Dictionary<string, ISimulationSystem> _byId = new Dictionary<string, ISimulationSystem>(StringComparer.Ordinal);
        private SystemTiming[] _timings = new SystemTiming[0];

        /// <summary>
        /// Sonda opcional de memoria asignada en el hilo de simulación (bytes acumulados). La
        /// fija la herramienta de diagnóstico (p. ej. <c>GC.GetAllocatedBytesForCurrentThread</c>);
        /// el núcleo no depende de ninguna API de motor o plataforma para ello.
        /// </summary>
        public Func<long> AllocationProbe { get; set; }
        private bool _initialized;
        private bool _shutdown;

        /// <summary>Si es verdadero, mide el coste de cada subsistema por ciclo (sin asignaciones).</summary>
        public bool ProfilingEnabled { get; set; }

        public int Count => _systems.Count;

        public bool IsInitialized => _initialized;

        /// <summary>Subsistemas en orden de ejecución (válido tras <see cref="InitializeAll"/>).</summary>
        public IReadOnlyList<ISimulationSystem> Systems => _systems;

        public void Register(ISimulationSystem system)
        {
            Guard.NotNull(system, nameof(system));
            if (_initialized)
            {
                throw new InvalidOperationException("No se pueden registrar subsistemas tras la inicialización del núcleo.");
            }

            string id = system.Id;
            Guard.NotNullOrWhiteSpace(id, "system.Id");
            Guard.NotNullOrWhiteSpace(system.DisplayName, "system.DisplayName");
            if (!system.Phase.IsDefined())
            {
                throw new ArgumentException("Fase no definida para el subsistema '" + id + "'.", nameof(system));
            }

            if (_byId.ContainsKey(id))
            {
                throw new InvalidOperationException("Identificador de subsistema duplicado: '" + id + "'.");
            }

            _byId.Add(id, system);
            _systems.Add(system);
        }

        public void InitializeAll(SimulationContext context)
        {
            Guard.NotNull(context, nameof(context));
            if (_initialized)
            {
                throw new InvalidOperationException("El planificador ya está inicializado.");
            }

            _systems.Sort(CompareExecutionOrder);
            _timings = new SystemTiming[_systems.Count];
            for (int i = 0; i < _systems.Count; i++)
            {
                _timings[i].Id = _systems[i].Id;
            }

            _initialized = true;
            for (int i = 0; i < _systems.Count; i++)
            {
                ISimulationSystem system = _systems[i];
                try
                {
                    system.Initialize(context);
                }
                catch (Exception ex)
                {
                    throw new SimulationFaultException(system.Id, system.DisplayName, 0, ex);
                }
            }
        }

        public void TickAll(in TickContext tick)
        {
            if (!_initialized || _shutdown)
            {
                throw new InvalidOperationException("El planificador no está operativo.");
            }

            bool profiling = ProfilingEnabled;
            Func<long> probe = profiling ? AllocationProbe : null;
            for (int i = 0; i < _systems.Count; i++)
            {
                ISimulationSystem system = _systems[i];
                long start = profiling ? Stopwatch.GetTimestamp() : 0;
                long allocStart = probe != null ? probe() : 0;
                try
                {
                    system.Tick(tick);
                }
                catch (SimulationFaultException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    throw new SimulationFaultException(system.Id, system.DisplayName, tick.Tick, ex);
                }

                if (profiling)
                {
                    RecordTiming(i, Stopwatch.GetTimestamp() - start);
                    if (probe != null) RecordAllocation(i, probe() - allocStart, tick.Tick);
                }
            }
        }

        /// <summary>
        /// Detiene los subsistemas en orden inverso. Las excepciones no interrumpen la
        /// secuencia; se devuelven para que el núcleo las notifique.
        /// </summary>
        public IReadOnlyList<SimulationFaultException> ShutdownAll()
        {
            var errors = new List<SimulationFaultException>();
            if (!_initialized || _shutdown)
            {
                return errors;
            }

            _shutdown = true;
            for (int i = _systems.Count - 1; i >= 0; i--)
            {
                ISimulationSystem system = _systems[i];
                try
                {
                    system.Shutdown();
                }
                catch (Exception ex)
                {
                    errors.Add(new SimulationFaultException(system.Id, system.DisplayName, -1, ex));
                }
            }

            return errors;
        }

        public bool Contains(string id)
        {
            return id != null && _byId.ContainsKey(id);
        }

        public ISimulationSystem GetById(string id)
        {
            ISimulationSystem system;
            if (id == null || !_byId.TryGetValue(id, out system))
            {
                throw new KeyNotFoundException("Subsistema no registrado: '" + id + "'.");
            }

            return system;
        }

        public bool TryGet<T>(out T system) where T : class
        {
            for (int i = 0; i < _systems.Count; i++)
            {
                if (_systems[i] is T match)
                {
                    system = match;
                    return true;
                }
            }

            system = null;
            return false;
        }

        public T Get<T>() where T : class
        {
            T system;
            if (!TryGet(out system))
            {
                throw new KeyNotFoundException("Subsistema no registrado: " + typeof(T).Name + ".");
            }

            return system;
        }

        public SystemTiming GetTiming(int index)
        {
            return _timings[index];
        }

        public bool TryGetTiming(string id, out SystemTiming timing)
        {
            for (int i = 0; i < _timings.Length; i++)
            {
                if (string.Equals(_timings[i].Id, id, StringComparison.Ordinal))
                {
                    timing = _timings[i];
                    return true;
                }
            }

            timing = default;
            return false;
        }

        /// <summary>Coste total medio de un ciclo completo (suma de medias por subsistema).</summary>
        public double TotalAverageMs
        {
            get
            {
                double total = 0;
                for (int i = 0; i < _timings.Length; i++)
                {
                    total += _timings[i].AverageMs;
                }

                return total;
            }
        }

        private void RecordTiming(int index, long elapsedTicks)
        {
            double ms = elapsedTicks * 1000.0 / Stopwatch.Frequency;
            ref SystemTiming t = ref _timings[index];
            t.LastMs = ms;
            t.AverageMs = t.Samples == 0 ? ms : t.AverageMs + (ms - t.AverageMs) * AverageSmoothing;
            if (ms > t.MaxMs)
            {
                t.MaxMs = ms;
            }

            t.Samples++;
        }

        private void RecordAllocation(int index, long bytes, long tick)
        {
            if (bytes <= 0) return;
            ref SystemTiming t = ref _timings[index];
            t.AllocatedBytes += bytes;
            t.AllocatingSamples++;
            if (bytes > t.MaxAllocatedBytes)
            {
                t.MaxAllocatedBytes = bytes;
                t.MaxAllocatedTick = tick;
            }
        }

        private static int CompareExecutionOrder(ISimulationSystem a, ISimulationSystem b)
        {
            int byPhase = ((int)a.Phase).CompareTo((int)b.Phase);
            if (byPhase != 0)
            {
                return byPhase;
            }

            int byOrder = a.Order.CompareTo(b.Order);
            return byOrder != 0 ? byOrder : string.CompareOrdinal(a.Id, b.Id);
        }
    }
}
