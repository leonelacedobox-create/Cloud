using System;

namespace Retaguardia.Core.Diagnostics
{
    /// <summary>
    /// Falla no recuperable dentro de un ciclo de simulación. El núcleo la captura,
    /// detiene el reloj, emite un parte FLASH y pasa a estado <c>Faulted</c>: el estado
    /// del mundo ya no es fiable y no se sigue simulando sobre él.
    /// </summary>
    public sealed class SimulationFaultException : Exception
    {
        public SimulationFaultException(string sourceId, string sourceName, long tick, Exception innerException)
            : base(BuildMessage(sourceId, tick, innerException), innerException)
        {
            SourceId = sourceId ?? string.Empty;
            SourceName = string.IsNullOrEmpty(sourceName) ? SourceId : sourceName;
            Tick = tick;
        }

        /// <summary>Identificador técnico del subsistema u orden que falló.</summary>
        public string SourceId { get; }

        /// <summary>Nombre operativo (para radio) del subsistema u orden que falló.</summary>
        public string SourceName { get; }

        /// <summary>Ciclo en el que se produjo la falla.</summary>
        public long Tick { get; }

        private static string BuildMessage(string sourceId, long tick, Exception inner)
        {
            string detail = inner == null ? "sin detalle" : inner.GetType().Name + ": " + inner.Message;
            return "Falla de simulación en '" + sourceId + "' (ciclo " + tick + "): " + detail;
        }
    }
}
