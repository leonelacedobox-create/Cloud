using Retaguardia.Core.Json;

namespace Retaguardia.Core.Persistence
{
    /// <summary>
    /// Servicio con estado que sobrevive al repliegue estratégico (0.0.61): la doctrina codificada y,
    /// en versiones siguientes, el árbol de doctrina y los veteranos. Al confirmar el repliegue, el
    /// servicio de composición pide a cada participante de la campaña que se cierra su legado bajo su
    /// clave y lo entrega al participante de la misma clave en la campaña nueva, ya arrancada y antes
    /// de su primer ciclo. Lo que no se entrega así se pierde con la campaña.
    /// </summary>
    public interface ILegacyParticipant
    {
        /// <summary>Clave estable y única del legado (p. ej. "prog.doctrine").</summary>
        string LegacyKey { get; }

        /// <summary>Lo que pasa a la campaña siguiente. Null o vacío si no hay nada que pasar.</summary>
        JsonObject CaptureLegacy();

        /// <summary>Recibe el legado de la campaña anterior en una campaña recién arrancada.</summary>
        void ApplyLegacy(JsonObject legacy);
    }
}
