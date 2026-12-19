using System;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Industry.Manual
{
    public enum StationStatus
    {
        /// <summary>Sin órdenes.</summary>
        Idle = 0,

        /// <summary>Ciclo en curso.</summary>
        Running = 1,

        /// <summary>Con cola, pero sin poder empezar el siguiente ciclo.</summary>
        Blocked = 2,

        /// <summary>Receta sin autorización del Alto Mando.</summary>
        Locked = 3,
    }

    public enum BlockReason
    {
        None = 0,
        MissingInputs = 1,
        StorageFull = 2,
    }

    /// <summary>
    /// Puesto manual de la base: ejecuta una receta por ciclos encolados. Las entradas se
    /// retiran al empezar el ciclo y las salidas se entregan al completarlo.
    /// </summary>
    public sealed class ManualStation
    {
        internal double[] BatchOutput;

        internal ManualStation(RecipeDefinition recipe)
        {
            Recipe = recipe;
            BatchOutput = new double[recipe.Outputs.Count];
        }

        public RecipeDefinition Recipe { get; }

        public string Id => Recipe.Id;

        /// <summary>Ciclos pendientes sin contar el que está en curso.</summary>
        public int Queued { get; internal set; }

        public bool Running { get; internal set; }

        /// <summary>Segundos base acumulados del ciclo en curso (la cadencia los acelera).</summary>
        public double ProgressSeconds { get; internal set; }

        public BlockReason Block { get; internal set; }

        /// <summary>Detalle del bloqueo al detenerse ("FALTA 0.4 KG LATÓN"); la cantidad es la de ese momento.</summary>
        public string BlockDetail { get; internal set; } = string.Empty;

        /// <summary>Código del motivo de detención (qué falta, no cuánto): evita partes repetidos y texto por ciclo.</summary>
        internal long BlockCode = -1;

        public bool Unlocked { get; internal set; }

        /// <summary>Ciclos completados en toda la campaña.</summary>
        public long CyclesCompleted { get; internal set; }

        /// <summary>Ciclos completados en el lote actual (se reinicia al vaciarse la cola).</summary>
        public int BatchCycles { get; internal set; }

        /// <summary>Ciclo de simulación en que se completó el último ciclo (-1 si nunca).</summary>
        public long LastCompletedTick { get; internal set; } = -1;

        /// <summary>Factor de cadencia vigente (modificadores).</summary>
        public double SpeedFactor { get; internal set; } = 1;

        /// <summary>Factor de rendimiento vigente (modificadores).</summary>
        public double YieldFactor { get; internal set; } = 1;

        /// <summary>Ciclos en cola incluido el que está en curso.</summary>
        public int Pending => Queued + (Running ? 1 : 0);

        /// <summary>Avance del ciclo en curso en [0, 1].</summary>
        public double Progress => Running ? Math.Min(1, ProgressSeconds / Recipe.Seconds) : 0;

        /// <summary>Duración efectiva de un ciclo en segundos de simulación.</summary>
        public double EffectiveCycleSeconds => SpeedFactor > 0 ? Recipe.Seconds / SpeedFactor : double.PositiveInfinity;

        public double SecondsRemaining => Running && SpeedFactor > 0 ? Math.Max(0, (Recipe.Seconds - ProgressSeconds) / SpeedFactor) : 0;

        public StationStatus Status
        {
            get
            {
                if (!Unlocked) return StationStatus.Locked;
                if (Running) return StationStatus.Running;
                return Queued > 0 ? StationStatus.Blocked : StationStatus.Idle;
            }
        }
    }
}
