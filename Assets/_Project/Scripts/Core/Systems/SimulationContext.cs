using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Events;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Stats;
using Retaguardia.Core.Timing;
using Retaguardia.Core.Trends;

namespace Retaguardia.Core.Systems
{
    /// <summary>
    /// Servicios del núcleo disponibles para subsistemas y órdenes: configuración
    /// congelada, registro de radio, calendario, reloj de solo lectura, flujos de azar
    /// deterministas y consulta de otros subsistemas.
    /// </summary>
    public sealed class SimulationContext
    {
        private readonly SortedDictionary<string, DeterministicRandom> _randomStreams =
            new SortedDictionary<string, DeterministicRandom>(StringComparer.Ordinal);

        private readonly SystemScheduler _scheduler;

        public SimulationContext(GameConfig config, MilitaryLog log, CampaignCalendar calendar, ISimulationClock clock,
            SystemScheduler scheduler)
        {
            Config = Guard.NotNull(config, nameof(config));
            Log = Guard.NotNull(log, nameof(log));
            Calendar = Guard.NotNull(calendar, nameof(calendar));
            Clock = Guard.NotNull(clock, nameof(clock));
            _scheduler = Guard.NotNull(scheduler, nameof(scheduler));
            if (!config.IsFrozen)
            {
                throw new ArgumentException("La configuración debe estar congelada antes de crear el contexto.", nameof(config));
            }

            Counters = Services.Register(new CampaignCounters());
            WatchBook = Services.Register(new WatchBook(log));
            Gauges = Services.Register(new GaugeRegistry());
            Gauges.RegisterCore(Counters);
        }

        public GameConfig Config { get; }

        public MilitaryLog Log { get; }

        public CampaignCalendar Calendar { get; }

        public ISimulationClock Clock { get; }

        /// <summary>Servicios de dominio registrados por los módulos.</summary>
        public ServiceRegistry Services { get; } = new ServiceRegistry();

        /// <summary>Modificadores de estadísticas (mejoras, doctrina, sectores, órdenes).</summary>
        public ModifierRegistry Modifiers { get; } = new ModifierRegistry();

        /// <summary>Bus de eventos de la partida (suscriptores de simulación y búferes de presentación).</summary>
        public EventBus Events { get; } = new EventBus();

        /// <summary>Contadores de campaña persistentes (también registrados como servicio).</summary>
        public CampaignCounters Counters { get; }

        /// <summary>Libro de guardia del puesto (0.0.73): partes anotados por el oficial de guardia.</summary>
        public WatchBook WatchBook { get; }

        /// <summary>Indicadores de la partida (0.0.74) para el registrador de tendencias; los registran los módulos.</summary>
        public GaugeRegistry Gauges { get; }

        public ulong Seed => Config.Seed;

        /// <summary>Flujos de azar creados, ordenados por identificador (para guardado y huella).</summary>
        public IReadOnlyDictionary<string, DeterministicRandom> RandomStreams => _randomStreams;

        /// <summary>
        /// Devuelve el flujo de azar identificado por <paramref name="streamId"/>, creándolo
        /// la primera vez a partir de la semilla raíz. La misma petición devuelve siempre la
        /// misma instancia.
        /// </summary>
        public DeterministicRandom GetRandomStream(string streamId)
        {
            Guard.NotNullOrWhiteSpace(streamId, nameof(streamId));
            DeterministicRandom stream;
            if (!_randomStreams.TryGetValue(streamId, out stream))
            {
                stream = DeterministicRandom.CreateStream(Config.Seed, streamId);
                _randomStreams.Add(streamId, stream);
            }

            return stream;
        }

        public T GetSystem<T>() where T : class
        {
            return _scheduler.Get<T>();
        }

        public bool TryGetSystem<T>(out T system) where T : class
        {
            return _scheduler.TryGet(out system);
        }
    }
}
