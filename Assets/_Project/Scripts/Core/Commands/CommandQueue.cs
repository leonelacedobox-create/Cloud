using System;
using System.Collections.Generic;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Systems;

namespace Retaguardia.Core.Commands
{
    /// <summary>
    /// Orden del jugador o de la automatización. Se aplica siempre al inicio de un ciclo,
    /// antes de cualquier fase, lo que la ancla a un índice de ciclo concreto y mantiene
    /// el determinismo con independencia de cuándo se pulsó el botón en tiempo real.
    /// Una orden inválida debe rechazarse con un parte de radio, no con una excepción.
    /// </summary>
    public interface ISimCommand
    {
        /// <summary>Nombre operativo de la orden para radio y diagnóstico.</summary>
        string Name { get; }

        void Execute(SimulationContext context, in TickContext tick);
    }

    /// <summary>
    /// Cola FIFO de órdenes pendientes. Las órdenes encoladas durante la ejecución de un
    /// ciclo (por otra orden o por un subsistema) se aplican en el ciclo siguiente.
    /// </summary>
    public sealed class CommandQueue
    {
        private readonly Queue<ISimCommand> _queue = new Queue<ISimCommand>();

        public int PendingCount => _queue.Count;

        public long ExecutedCount { get; private set; }

        public void Enqueue(ISimCommand command)
        {
            Guard.NotNull(command, nameof(command));
            _queue.Enqueue(command);
        }

        /// <summary>Descarta las órdenes pendientes (p. ej. al cargar partida). Devuelve cuántas había.</summary>
        public int Clear()
        {
            int discarded = _queue.Count;
            _queue.Clear();
            return discarded;
        }

        internal void ExecutePending(SimulationContext context, in TickContext tick)
        {
            int due = _queue.Count;
            for (int i = 0; i < due; i++)
            {
                ISimCommand command = _queue.Dequeue();
                try
                {
                    command.Execute(context, tick);
                }
                catch (Exception ex)
                {
                    string name = string.IsNullOrEmpty(command.Name) ? command.GetType().Name : command.Name;
                    throw new SimulationFaultException("orden:" + command.GetType().Name, "ORDEN " + name, tick.Tick, ex);
                }

                ExecutedCount++;
            }
        }
    }
}
