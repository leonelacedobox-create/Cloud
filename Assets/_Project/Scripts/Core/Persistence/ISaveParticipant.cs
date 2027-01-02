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
        private readonly List<string> _notices = new List<string>();
        private readonly List<string> _restored = new List<string>();
        private readonly List<string> _fresh = new List<string>();
        private readonly List<string> _discarded = new List<string>();
        private readonly List<string> _retained = new List<string>();

        public RestoreContext(SimulationContext simulation)
        {
            Simulation = Guard.NotNull(simulation, nameof(simulation));
        }

        public SimulationContext Simulation { get; }

        /// <summary>Todos los avisos de la restauración, incluidos los de participantes sin datos en el archivo.</summary>
        public IReadOnlyList<string> Warnings => _warnings;

        /// <summary>
        /// Avisos que merecen parte por radio uno a uno (0.0.93): todos menos los de participantes sin datos, que en una
        /// partida de una versión anterior son la norma y se dan en un solo parte.
        /// </summary>
        public IReadOnlyList<string> Notices => _notices;

        /// <summary>Participantes restaurados desde sus datos del archivo, por clave (0.0.93).</summary>
        public IReadOnlyList<string> Restored => _restored;

        /// <summary>Participantes sin datos en el archivo: arrancan con su estado inicial (0.0.93).</summary>
        public IReadOnlyList<string> Fresh => _fresh;

        /// <summary>Datos del archivo sin participante que los lea, descartados (0.0.93).</summary>
        public IReadOnlyList<string> Discarded => _discarded;

        /// <summary>Datos del archivo sin participante que los lea, conservados para reescribirlos al archivar (0.0.93).</summary>
        public IReadOnlyList<string> Retained => _retained;

        /// <summary>
        /// Conservar los datos sin destinatario en lugar de descartarlos (0.0.93): para un archivo de una versión posterior,
        /// cuyos subsistemas nuevos esta versión no conoce; así, al volver a la versión posterior, no se han perdido.
        /// </summary>
        public bool RetainOrphans { get; set; }

        public void Warn(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            _warnings.Add(message);
            _notices.Add(message);
        }

        internal void NoteRestored(string key) => _restored.Add(key);

        internal void NoteFresh(string key, string message)
        {
            _fresh.Add(key);
            if (!string.IsNullOrEmpty(message)) _warnings.Add(message);
        }

        internal void NoteDiscarded(string key, string message)
        {
            _discarded.Add(key);
            Warn(message);
        }

        internal void NoteRetained(string key, string message)
        {
            _retained.Add(key);
            Warn(message);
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
