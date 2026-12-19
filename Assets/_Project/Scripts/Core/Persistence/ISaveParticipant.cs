using System;
using System.Collections.Generic;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Core.Systems;

namespace Retaguardia.Core.Persistence
{
    /// <summary>
    /// Estado persistente de un subsistema o servicio. El núcleo descubre a los participantes
    /// entre los subsistemas registrados y los servicios del contexto; cada uno escribe y lee
    /// su propio objeto JSON bajo una clave estable.
    /// </summary>
    public interface ISaveParticipant
    {
        /// <summary>Clave estable y única dentro de la partida (p. ej. "eco.state").</summary>
        string SaveKey { get; }

        JsonObject CaptureState();

        /// <summary>
        /// Restaura el estado tras <c>InitializeAll</c> y antes del primer ciclo. Los datos
        /// desconocidos o retirados del catálogo se omiten con aviso, nunca con excepción.
        /// </summary>
        void RestoreState(JsonObject state, RestoreContext context);
    }

    /// <summary>
    /// Subsistema o servicio con estado derivado (factores, banderas en caché) que depende de
    /// varios participantes. Se invoca una vez restaurados todos, antes del primer ciclo, para
    /// que la partida cargada arranque con el mismo estado derivado que la original.
    /// </summary>
    public interface IRestoreFinalizer
    {
        void OnRestoreCompleted(RestoreContext context);
    }

    /// <summary>Contexto de restauración: avisos no fatales y acceso a la simulación.</summary>
    public sealed class RestoreContext
    {
        private readonly List<string> _warnings = new List<string>();

        public RestoreContext(SimulationContext simulation)
        {
            Simulation = Guard.NotNull(simulation, nameof(simulation));
        }

        public SimulationContext Simulation { get; }

        public IReadOnlyList<string> Warnings => _warnings;

        public void Warn(string message)
        {
            if (!string.IsNullOrEmpty(message)) _warnings.Add(message);
        }
    }

    /// <summary>Error de partida guardada (formato, integridad o compatibilidad).</summary>
    public sealed class SaveDataException : Exception
    {
        public SaveDataException(string message) : base(message)
        {
        }

        public SaveDataException(string message, Exception inner) : base(message, inner)
        {
        }
    }
}
