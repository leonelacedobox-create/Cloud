using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Text;

namespace Retaguardia.Core.Systems
{
    /// <summary>
    /// Subsistema de simulación en C# puro (sin MonoBehaviour). Reglas de determinismo:
    /// <list type="number">
    /// <item>El estado solo cambia dentro de <see cref="Tick"/> o de órdenes encoladas.</item>
    /// <item>El azar se obtiene únicamente de <see cref="SimulationContext.GetRandomStream"/>.</item>
    /// <item>Prohibido consultar hora del sistema, tiempo real o APIs de Unity.</item>
    /// <item>Las colecciones que afectan al estado se recorren en orden determinista.</item>
    /// <item>Los cálculos usan <see cref="TickContext.DeltaSeconds"/>, nunca tiempo real.</item>
    /// </list>
    /// </summary>
    public interface ISimulationSystem
    {
        /// <summary>Identificador técnico estable y único (p. ej. "sim.calendar"). Deriva el flujo de azar.</summary>
        string Id { get; }

        /// <summary>Nombre operativo para radio (p. ej. "CALENDARIO DE CAMPAÑA").</summary>
        string DisplayName { get; }

        SimulationPhase Phase { get; }

        /// <summary>Orden dentro de la fase (ascendente).</summary>
        int Order { get; }

        void Initialize(SimulationContext context);

        void Tick(in TickContext tick);

        void Shutdown();
    }

    /// <summary>
    /// Base con utilidades comunes: acceso al contexto y emisión de partes con el
    /// indicativo del subsistema.
    /// </summary>
    public abstract class SimulationSystemBase : ISimulationSystem
    {
        public abstract string Id { get; }

        public abstract string DisplayName { get; }

        public abstract SimulationPhase Phase { get; }

        public virtual int Order => 0;

        /// <summary>Indicativo de radio con el que emite este subsistema.</summary>
        protected virtual string Callsign => DisplayName;

        protected SimulationContext Context { get; private set; }

        protected MilitaryLog Log => Context.Log;

        public bool IsInitialized => Context != null;

        public void Initialize(SimulationContext context)
        {
            Context = Guard.NotNull(context, nameof(context));
            OnInitialize();
        }

        public abstract void Tick(in TickContext tick);

        public virtual void Shutdown()
        {
        }

        protected virtual void OnInitialize()
        {
        }

        protected LogEntry Report(LogChannel channel, Precedence precedence, string message)
        {
            return Context.Log.Post(channel, precedence, Callsign, message);
        }

        private TextComposer _draft;

        /// <summary>
        /// Búfer del subsistema para redactar un parte sin cadenas intermedias (0.0.95), vacío al pedirlo. Se redacta y se da
        /// con <see cref="Report(LogChannel, Precedence, TextComposer)"/> antes de pedirlo otra vez.
        /// </summary>
        protected TextComposer Draft() => (_draft ??= new TextComposer(256)).Begin();

        /// <summary>Da el parte redactado en <paramref name="message"/>: el mismo que con su texto como cadena (0.0.95).</summary>
        protected LogEntry Report(LogChannel channel, Precedence precedence, TextComposer message)
        {
            return Context.Log.Post(channel, precedence, Callsign, message);
        }
    }
}
