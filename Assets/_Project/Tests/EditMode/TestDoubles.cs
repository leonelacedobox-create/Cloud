using System;
using System.Collections.Generic;
using Retaguardia.Core;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Tests
{
    /// <summary>Receptor de ciclos que registra los índices recibidos.</summary>
    internal sealed class RecordingTickTarget : ITickTarget
    {
        public readonly List<long> Ticks = new List<long>();

        public Action<long> OnTick;

        public void ExecuteTick(long tick)
        {
            Ticks.Add(tick);
            OnTick?.Invoke(tick);
        }
    }

    /// <summary>
    /// Subsistema de prueba que consume azar y acumula estado: permite verificar que la
    /// huella depende solo de semilla, órdenes y número de ciclos.
    /// </summary>
    internal sealed class NoiseProbeSystem : SimulationSystemBase, IStateHashContributor
    {
        private DeterministicRandom _random;

        public NoiseProbeSystem(string id = "test.noise", SimulationPhase phase = SimulationPhase.Production, int order = 0)
        {
            Id = id;
            Phase = phase;
            Order = order;
        }

        public override string Id { get; }

        public override string DisplayName => "SONDA " + Id;

        public override SimulationPhase Phase { get; }

        public override int Order { get; }

        public double Accumulator { get; set; }

        public long Events { get; private set; }

        public long TicksSeen { get; private set; }

        protected override void OnInitialize()
        {
            _random = Context.GetRandomStream(Id);
        }

        public override void Tick(in TickContext tick)
        {
            TicksSeen++;
            Accumulator += _random.NextDouble() * tick.DeltaSeconds;
            if (_random.Chance(0.05))
            {
                Events++;
            }
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Accumulator).Add(Events).Add(TicksSeen);
        }
    }

    /// <summary>Subsistema que registra su orden de ejecución y ciclo de vida en una lista compartida.</summary>
    internal sealed class OrderProbeSystem : SimulationSystemBase
    {
        private readonly List<string> _journal;

        public OrderProbeSystem(string id, SimulationPhase phase, int order, List<string> journal)
        {
            Id = id;
            Phase = phase;
            Order = order;
            _journal = journal;
        }

        public override string Id { get; }

        public override string DisplayName => "SONDA " + Id;

        public override SimulationPhase Phase { get; }

        public override int Order { get; }

        protected override void OnInitialize()
        {
            _journal.Add("init:" + Id);
        }

        public override void Tick(in TickContext tick)
        {
            _journal.Add("tick:" + Id + ":" + tick.Tick);
        }

        public override void Shutdown()
        {
            _journal.Add("shutdown:" + Id);
        }
    }

    /// <summary>Subsistema que lanza una excepción en el ciclo indicado.</summary>
    internal sealed class FaultingSystem : SimulationSystemBase
    {
        private readonly long _failAtTick;

        public FaultingSystem(long failAtTick)
        {
            _failAtTick = failAtTick;
        }

        public override string Id => "test.faulting";

        public override string DisplayName => "SONDA DEFECTUOSA";

        public override SimulationPhase Phase => SimulationPhase.Frontline;

        public long LastTick { get; private set; }

        public override void Tick(in TickContext tick)
        {
            LastTick = tick.Tick;
            if (tick.Tick == _failAtTick)
            {
                throw new InvalidOperationException("fallo provocado");
            }
        }
    }

    /// <summary>Módulo de prueba que instala los subsistemas indicados.</summary>
    internal sealed class TestModule : IGameModule
    {
        private readonly ISimulationSystem[] _systems;

        public TestModule(string name, params ISimulationSystem[] systems)
        {
            Name = name;
            _systems = systems;
        }

        public string Name { get; }

        public void Install(GameManager game)
        {
            foreach (ISimulationSystem system in _systems)
            {
                game.RegisterSystem(system);
            }
        }
    }

    /// <summary>Orden de prueba: suma un valor a la sonda y anota el ciclo de aplicación.</summary>
    internal sealed class AddToProbeCommand : ISimCommand
    {
        private readonly NoiseProbeSystem _probe;
        private readonly double _amount;
        private readonly List<long> _appliedAt;

        public AddToProbeCommand(NoiseProbeSystem probe, double amount, List<long> appliedAt = null)
        {
            _probe = probe;
            _amount = amount;
            _appliedAt = appliedAt;
        }

        public string Name => "AJUSTE DE SONDA";

        public void Execute(SimulationContext context, in TickContext tick)
        {
            _probe.Accumulator += _amount;
            _appliedAt?.Add(tick.Tick);
        }
    }

    /// <summary>Orden que encola otra orden durante su ejecución.</summary>
    internal sealed class ChainCommand : ISimCommand
    {
        private readonly CommandQueue _queue;
        private readonly ISimCommand _next;
        private readonly List<long> _appliedAt;

        public ChainCommand(CommandQueue queue, ISimCommand next, List<long> appliedAt)
        {
            _queue = queue;
            _next = next;
            _appliedAt = appliedAt;
        }

        public string Name => "ORDEN ENCADENADA";

        public void Execute(SimulationContext context, in TickContext tick)
        {
            _appliedAt.Add(tick.Tick);
            _queue.Enqueue(_next);
        }
    }

    /// <summary>Destino de radio en memoria.</summary>
    internal sealed class ListLogSink : ILogSink
    {
        public readonly List<LogEntry> Entries = new List<LogEntry>();

        public Action<LogEntry> OnWrite;

        public void Write(in LogEntry entry)
        {
            Entries.Add(entry);
            OnWrite?.Invoke(entry);
        }
    }

    internal sealed class ThrowingLogSink : ILogSink
    {
        public void Write(in LogEntry entry)
        {
            throw new InvalidOperationException("destino defectuoso");
        }
    }

    /// <summary>Reloj manual para probar el sellado de partes.</summary>
    internal sealed class ManualClock : ISimulationClock
    {
        public long CurrentTick { get; set; }

        public int TicksPerSecond { get; set; } = 10;

        public double SimulationSeconds => CurrentTick / (double)TicksPerSecond;

        public CampaignTime CurrentTime { get; set; }

        public DayPhase CurrentPhase { get; set; }
    }

    internal static class TestGames
    {
        /// <summary>
        /// Configuración rápida para pruebas: sin perfilado (resultado idéntico, menos ruido) y sin incidentes tácticos
        /// aleatorios (0.0.66), para que cada prueba mida solo su sistema; las pruebas de incidentes usan <see cref="WithIncidents"/>.
        /// </summary>
        public static GameConfig Config(ulong seed = GameConfig.DefaultSeed)
        {
            return new GameConfig { Seed = seed, ProfileSystems = false, RandomIncidents = false, DynamicWeather = false };
        }

        /// <summary>Configuración de pruebas con los incidentes tácticos aleatorios activados (0.0.66).</summary>
        public static GameConfig WithIncidents(ulong seed = GameConfig.DefaultSeed)
        {
            return new GameConfig { Seed = seed, ProfileSystems = false };
        }

        /// <summary>
        /// Anula el sostenimiento de los puestos avanzados (0.0.33): sin dotación inicial ni
        /// consumo, para pruebas que miden existencias exactas en los depósitos de los puestos.
        /// </summary>
        public static void NoUpkeep(GameManager game)
            => game.Context.Modifiers.SetSource("test.upkeep", new[] { new StatModifier(StatKeys.OutpostUpkeep, ModifierKind.Multiply, 0) });
    }
}
