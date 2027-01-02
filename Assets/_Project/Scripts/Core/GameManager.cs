using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;

namespace Retaguardia.Core
{
    /// <summary>
    /// Núcleo del juego en C# puro. Posee el reloj (<see cref="TickEngine"/>), el
    /// calendario de campaña, el registro de radio, la cola de órdenes y el planificador
    /// de subsistemas, y gobierna el ciclo de vida: Created → Running → (Faulted) → Shutdown.
    ///
    /// El host (MonoBehaviour en Unity, consola sin cabeza, pruebas) solo hace tres cosas:
    /// instalar módulos, llamar a <see cref="Start"/> y entregar el tiempo real de cada
    /// cuadro a <see cref="Update"/>. Toda la lógica vive aquí y en los subsistemas.
    ///
    /// Orden de un ciclo: órdenes encoladas → fases Environment → Production → Logistics →
    /// Frontline → Resolution → Reporting.
    /// </summary>
    public sealed class GameManager : ITickTarget, ISimulationClock, IDisposable
    {
        private readonly TickEngine _engine;
        private readonly SystemScheduler _scheduler = new SystemScheduler();
        private readonly CommandQueue _commands = new CommandQueue();
        private readonly List<string> _modules = new List<string>();
        private readonly List<KeyValuePair<string, JsonObject>> _retained = new List<KeyValuePair<string, JsonObject>>();
        private SimSpeed _lastActiveSpeed;
        private GameState _state = GameState.Created;
        private bool _closing;

        public GameManager(GameConfig config)
        {
            Guard.NotNull(config, nameof(config));
            config.EnsureValid();
            Config = config.IsFrozen ? config : config.Clone().Freeze();

            Calendar = new CampaignCalendar(Config.TicksPerSecond, Config.CampaignSecondsPerSimSecond, Config.CampaignStart,
                Config.DawnHour, Config.DuskHour);
            _engine = new TickEngine(this, Config.TicksPerSecond, Config.MaxTicksPerFrame, Config.MaxFrameDeltaSeconds);
            _engine.FrameBudgetMs = Config.FrameBudgetMs;
            Performance.BudgetMs = Config.FrameBudgetMs;
            _engine.SpeedChanged += OnEngineSpeedChanged;

            Log = new MilitaryLog(Config.LogCapacity, Config.LogCoalesceWindowTicks);
            Log.AttachClock(this);

            _scheduler.ProfilingEnabled = Config.ProfileSystems;
            Context = new SimulationContext(Config, Log, Calendar, this, _scheduler);
            _lastActiveSpeed = Config.InitialSpeed == SimSpeed.Paused ? SimSpeed.X1 : Config.InitialSpeed;
        }

        /// <summary>Cambio de estado del ciclo de vida (anterior, nuevo).</summary>
        public event Action<GameState, GameState> StateChanged;

        /// <summary>Cambio efectivo de cadencia (anterior, nueva).</summary>
        public event Action<SimSpeed, SimSpeed> SpeedChanged;

        /// <summary>Configuración congelada en uso.</summary>
        public GameConfig Config { get; }

        public GameState State => _state;

        public bool IsRunning => _state == GameState.Running;

        public MilitaryLog Log { get; }

        public CampaignCalendar Calendar { get; }

        public SimulationContext Context { get; }

        public SystemScheduler Systems => _scheduler;

        public CommandQueue Commands => _commands;

        /// <summary>Motor de ciclos (diagnóstico: ciclos descartados, tiempo recortado, alfa).</summary>
        public TickEngine Engine => _engine;

        /// <summary>0.0.79: monitor de rendimiento por cuadro del host (simulación, interfaz, memoria, recolecciones).</summary>
        public PerformanceMonitor Performance { get; } = new PerformanceMonitor();

        /// <summary>
        /// 0.0.79: presupuesto de tiempo real de simulación por cuadro (ms; 0 = sin presupuesto). Solo reparte los ciclos
        /// entre cuadros: no cambia la simulación.
        /// </summary>
        public void SetFrameBudget(double milliseconds)
        {
            _engine.FrameBudgetMs = milliseconds;
            Performance.BudgetMs = _engine.FrameBudgetMs;
        }

        public SimSpeed Speed => _engine.Speed;

        public bool IsPaused => _engine.IsPaused;

        /// <summary>Módulos instalados, en orden de instalación.</summary>
        public IReadOnlyList<string> InstalledModules => _modules;

        /// <summary>
        /// Datos de participantes que esta versión no conoce, conservados de un archivo de una versión posterior (0.0.93):
        /// la instantánea los reescribe tal cual para no perderlos.
        /// </summary>
        public IReadOnlyList<KeyValuePair<string, JsonObject>> RetainedParticipants => _retained;

        internal void Retain(string key, JsonObject data)
        {
            for (int i = 0; i < _retained.Count; i++)
            {
                if (_retained[i].Key == key) return;
            }

            _retained.Add(new KeyValuePair<string, JsonObject>(key, data));
        }

        /// <summary>Última falla crítica (null si no ha habido).</summary>
        public SimulationFaultException LastFault { get; private set; }

        // ISimulationClock
        public long CurrentTick => _engine.ActiveTick;

        public int TicksPerSecond => _engine.TicksPerSecond;

        public double SimulationSeconds => _engine.ActiveTick / (double)_engine.TicksPerSecond;

        public CampaignTime CurrentTime => Calendar.TimeAtTick(_engine.ActiveTick);

        public DayPhase CurrentPhase => Calendar.PhaseAt(CurrentTime);

        /// <summary>Instala un módulo. Solo antes de <see cref="Start"/>.</summary>
        public void Install(IGameModule module)
        {
            Guard.NotNull(module, nameof(module));
            RequireState(GameState.Created, "instalar módulos");
            string name = Guard.NotNullOrWhiteSpace(module.Name, "module.Name");
            if (_modules.Contains(name))
            {
                throw new InvalidOperationException("Módulo ya instalado: '" + name + "'.");
            }

            module.Install(this);
            _modules.Add(name);
        }

        /// <summary>Registra un subsistema. Solo antes de <see cref="Start"/> (normalmente desde un módulo).</summary>
        public void RegisterSystem(ISimulationSystem system)
        {
            RequireState(GameState.Created, "registrar subsistemas");
            _scheduler.Register(system);
        }

        /// <summary>
        /// Inicializa los subsistemas, emite la secuencia de arranque y pone el reloj en
        /// marcha a la cadencia inicial configurada.
        /// </summary>
        public void Start()
        {
            Begin(null);
        }

        /// <summary>
        /// Arranca restaurando una instantánea (<see cref="GameSnapshot.Capture"/>): inicializa los
        /// subsistemas, restaura ciclo, azar, participantes e historial de radio, y reanuda.
        /// Lanza <see cref="SaveDataException"/> si la instantánea no es compatible; en ese caso el
        /// núcleo queda inutilizable y debe crearse uno nuevo.
        /// </summary>
        public RestoreContext StartFromSnapshot(JsonObject snapshot) => StartFromSnapshot(snapshot, false);

        /// <summary>
        /// Como <see cref="StartFromSnapshot(JsonObject)"/>; con <paramref name="retainOrphans"/> conserva los datos sin
        /// destinatario (archivo de una versión posterior) para reescribirlos al archivar (0.0.93).
        /// </summary>
        public RestoreContext StartFromSnapshot(JsonObject snapshot, bool retainOrphans)
        {
            Guard.NotNull(snapshot, nameof(snapshot));
            return Begin(snapshot, retainOrphans);
        }

        private RestoreContext Begin(JsonObject snapshot, bool retainOrphans = false)
        {
            RequireState(GameState.Created, "iniciar operaciones");

            Log.Routine(LogChannel.System, Callsigns.Kernel, GameVersion.Label + ". NÚCLEO DE SIMULACIÓN EN LÍNEA");
            Log.Routine(LogChannel.System, Callsigns.Kernel, string.Format(CultureInfo.InvariantCulture,
                "FRECUENCIA {0} CICLOS/S. ESCALA {1}. SEMILLA {2}",
                Config.TicksPerSecond, Calendar.DescribeScale(), Config.SeedHex));

            try
            {
                _scheduler.InitializeAll(Context);
            }
            catch (SimulationFaultException fault)
            {
                EnterFault(fault);
                return null;
            }

            RestoreContext restore = null;
            if (snapshot != null)
            {
                restore = new RestoreContext(Context) { RetainOrphans = retainOrphans };
                try
                {
                    GameSnapshot.Restore(this, snapshot, restore);
                }
                catch (JsonException ex)
                {
                    SetState(GameState.Shutdown);
                    throw new SaveDataException("Partida guardada ilegible: " + ex.Message, ex);
                }
                catch (SaveDataException)
                {
                    SetState(GameState.Shutdown);
                    throw;
                }
            }

            for (int i = 0; i < _scheduler.Systems.Count; i++)
            {
                Log.Routine(LogChannel.System, Callsigns.Kernel, "SUBSISTEMA EN LÍNEA: " + _scheduler.Systems[i].DisplayName);
            }

            CampaignTime now = CurrentTime;
            if (snapshot == null)
            {
                Log.Routine(LogChannel.Command, Callsigns.Command, string.Format(CultureInfo.InvariantCulture,
                    "INICIO DE OPERACIONES. {0}, {1}. {2} MÓDULO(S), {3} SUBSISTEMA(S) OPERATIVO(S)",
                    now, Calendar.PhaseAt(now).ToLabel(), _modules.Count, _scheduler.Count));
            }
            else
            {
                // Un parte por aviso; los subsistemas sin datos (archivo de una versión anterior) en uno solo (0.0.93).
                if (restore.Fresh.Count > 0)
                {
                    Log.Routine(LogChannel.System, Callsigns.Kernel, string.Format(CultureInfo.InvariantCulture,
                        "RESTAURACIÓN: {0} SUBSISTEMA(S) SIN DATOS EN EL ARCHIVO: ARRANCAN CON SU ESTADO INICIAL", restore.Fresh.Count));
                }

                for (int i = 0; i < restore.Notices.Count; i++)
                {
                    Log.Priority(LogChannel.System, Callsigns.Kernel, "RESTAURACIÓN: " + restore.Notices[i]);
                }

                Log.Routine(LogChannel.Command, Callsigns.Command, string.Format(CultureInfo.InvariantCulture,
                    "REANUDACIÓN DE OPERACIONES. {0}, {1}. CICLO {2}. {3} MÓDULO(S), {4} SUBSISTEMA(S) OPERATIVO(S)",
                    now, Calendar.PhaseAt(now).ToLabel(), _engine.CompletedTicks, _modules.Count, _scheduler.Count));
            }

            SetState(GameState.Running);
            _engine.SetSpeed(Config.InitialSpeed);
            return restore;
        }

        /// <summary>
        /// Entrega el tiempo real transcurrido desde el cuadro anterior. Devuelve los ciclos
        /// ejecutados. Sin efecto fuera del estado Running.
        /// </summary>
        public int Update(double realDeltaSeconds)
        {
            if (_state != GameState.Running)
            {
                return 0;
            }

            long droppedBefore = _engine.DroppedTicks;
            int executed;
            Performance.BeginFrame(realDeltaSeconds);
            try
            {
                executed = _engine.Advance(realDeltaSeconds);
            }
            catch (SimulationFaultException fault)
            {
                EnterFault(fault);
                return 0;
            }

            Performance.NoteSimulation(executed, executed > 0 ? _engine.LastAdvanceMs : 0, _engine.Backlog);

            if (_engine.DroppedTicks > droppedBefore)
            {
                Log.Priority(LogChannel.System, Callsigns.Kernel, "DESFASE DE RELOJ. CICLOS DESCARTADOS POR SOBRECARGA");
            }

            return executed;
        }

        /// <summary>
        /// Ejecuta exactamente <paramref name="ticks"/> ciclos con independencia de la cadencia.
        /// Devuelve los ciclos completados (menos si ocurre una falla).
        /// </summary>
        public long Step(long ticks)
        {
            Guard.NonNegative(ticks, nameof(ticks));
            if (_state != GameState.Running)
            {
                return 0;
            }

            long before = _engine.CompletedTicks;
            try
            {
                _engine.Step(ticks);
            }
            catch (SimulationFaultException fault)
            {
                EnterFault(fault);
            }

            return _engine.CompletedTicks - before;
        }

        /// <summary>Cambia la cadencia. Devuelve falso si el núcleo no está en operaciones.</summary>
        public bool SetSpeed(SimSpeed speed)
        {
            if (_state != GameState.Running)
            {
                return false;
            }

            _engine.SetSpeed(speed);
            return true;
        }

        /// <summary>Alterna pausa y la última cadencia activa.</summary>
        public bool TogglePause()
        {
            return SetSpeed(_engine.IsPaused ? _lastActiveSpeed : SimSpeed.Paused);
        }

        /// <summary>Recorre x1 → x2 → x4 → x1. Desde pausa, reanuda a la última cadencia activa.</summary>
        public bool CycleSpeed()
        {
            return SetSpeed(_engine.IsPaused ? _lastActiveSpeed : _engine.Speed.NextActive());
        }

        /// <summary>Encola una orden para el inicio del próximo ciclo.</summary>
        public void Enqueue(ISimCommand command)
        {
            if (_state == GameState.Shutdown || _state == GameState.Faulted)
            {
                throw new InvalidOperationException("El núcleo no acepta órdenes en estado " + _state + ".");
            }

            _commands.Enqueue(command);
        }

        /// <summary>
        /// Huella determinista del estado: ciclo, semilla, estado de cada subsistema que
        /// contribuye (en orden de ejecución) y de cada flujo de azar (por identificador).
        /// </summary>
        public ulong ComputeStateHash()
        {
            var hasher = new StateHasher();
            hasher.Add(_engine.CompletedTicks).Add(Config.Seed);

            IReadOnlyList<ISimulationSystem> systems = _scheduler.Systems;
            for (int i = 0; i < systems.Count; i++)
            {
                if (systems[i] is IStateHashContributor contributor)
                {
                    hasher.Add(systems[i].Id);
                    contributor.WriteStateHash(hasher);
                }
            }

            foreach (KeyValuePair<string, DeterministicRandom> stream in Context.RandomStreams)
            {
                hasher.Add(stream.Key).Add(stream.Value.GetState());
            }

            // Servicios de estado de módulo (en orden de registro, determinista).
            IReadOnlyList<object> services = Context.Services.All;
            for (int i = 0; i < services.Count; i++)
            {
                if (services[i] is IStateHashContributor serviceContributor)
                {
                    hasher.Add(services[i].GetType().Name);
                    serviceContributor.WriteStateHash(hasher);
                }
            }

            Context.Modifiers.WriteStateHash(hasher);
            return hasher.Value;
        }

        /// <summary>
        /// Huella de estado desglosada por componente (0.0.93): ciclo, cada subsistema y servicio que contribuye, cada flujo
        /// de azar y los modificadores. Sirve para localizar qué componente difiere cuando dos núcleos que deberían ser
        /// idénticos (una partida y su recarga) no dan la misma huella.
        /// </summary>
        public IReadOnlyList<KeyValuePair<string, ulong>> ComputeStateHashParts()
        {
            var parts = new List<KeyValuePair<string, ulong>>();
            parts.Add(new KeyValuePair<string, ulong>("CICLO", new StateHasher().Add(_engine.CompletedTicks).Add(Config.Seed).Value));
            IReadOnlyList<ISimulationSystem> systems = _scheduler.Systems;
            for (int i = 0; i < systems.Count; i++)
            {
                if (systems[i] is IStateHashContributor contributor)
                {
                    var h = new StateHasher();
                    contributor.WriteStateHash(h);
                    parts.Add(new KeyValuePair<string, ulong>("SUBSISTEMA " + systems[i].Id, h.Value));
                }
            }

            foreach (KeyValuePair<string, DeterministicRandom> stream in Context.RandomStreams)
            {
                parts.Add(new KeyValuePair<string, ulong>("AZAR " + stream.Key, new StateHasher().Add(stream.Value.GetState()).Value));
            }

            IReadOnlyList<object> services = Context.Services.All;
            for (int i = 0; i < services.Count; i++)
            {
                if (services[i] is IStateHashContributor serviceContributor)
                {
                    var h = new StateHasher();
                    serviceContributor.WriteStateHash(h);
                    parts.Add(new KeyValuePair<string, ulong>("SERVICIO " + services[i].GetType().Name, h.Value));
                }
            }

            var m = new StateHasher();
            Context.Modifiers.WriteStateHash(m);
            parts.Add(new KeyValuePair<string, ulong>("MODIFICADORES", m.Value));
            return parts;
        }

        /// <summary>Detiene subsistemas (orden inverso) y cierra operaciones. Idempotente.</summary>
        public void Shutdown()
        {
            if (_state == GameState.Shutdown)
            {
                return;
            }

            if (_engine.IsExecuting)
            {
                throw new InvalidOperationException("No se puede detener el núcleo desde dentro de un ciclo.");
            }

            _closing = true;
            _engine.SetSpeed(SimSpeed.Paused);

            IReadOnlyList<SimulationFaultException> errors = _scheduler.ShutdownAll();
            for (int i = 0; i < errors.Count; i++)
            {
                Log.Immediate(LogChannel.System, Callsigns.Kernel, "FALLA AL DETENER SUBSISTEMA " + errors[i].SourceName);
            }

            int discarded = _commands.Clear();
            if (discarded > 0)
            {
                Log.Priority(LogChannel.Command, Callsigns.Command, discarded + " ORDEN(ES) PENDIENTE(S) ANULADA(S) POR CIERRE");
            }

            Log.Routine(LogChannel.Command, Callsigns.Command, string.Format(CultureInfo.InvariantCulture,
                "FIN DE OPERACIONES. NÚCLEO DETENIDO EN CICLO {0} ({1})", _engine.CompletedTicks, CurrentTime));

            SetState(GameState.Shutdown);
        }

        public void Dispose()
        {
            Shutdown();
        }

        void ITickTarget.ExecuteTick(long tick)
        {
            CampaignTime time = Calendar.TimeAtTick(tick);
            var context = new TickContext(tick, _engine.TickDuration, tick / (double)_engine.TicksPerSecond, time,
                Calendar.PhaseAt(time));

            _commands.ExecutePending(Context, context);
            _scheduler.TickAll(context);
        }

        private void EnterFault(SimulationFaultException fault)
        {
            LastFault = fault;
            _engine.SetSpeed(SimSpeed.Paused);
            SetState(GameState.Faulted);

            string detail = fault.InnerException != null ? fault.InnerException.Message : fault.Message;
            Log.Flash(LogChannel.System, Callsigns.Kernel, string.Format(CultureInfo.InvariantCulture,
                "FALLA CRÍTICA EN {0}, CICLO {1}: {2}. SIMULACIÓN DETENIDA",
                fault.SourceName, fault.Tick, detail));
        }

        private void OnEngineSpeedChanged(SimSpeed previous, SimSpeed current)
        {
            if (current != SimSpeed.Paused)
            {
                _lastActiveSpeed = current;
            }

            if (_state == GameState.Running && !_closing)
            {
                Log.Routine(LogChannel.System, Callsigns.Kernel, current == SimSpeed.Paused
                    ? "RELOJ DE CAMPAÑA EN PAUSA"
                    : "RELOJ DE CAMPAÑA A CADENCIA " + current.ToLabel());
            }

            SpeedChanged?.Invoke(previous, current);
        }

        private void SetState(GameState next)
        {
            if (next == _state)
            {
                return;
            }

            GameState previous = _state;
            _state = next;
            StateChanged?.Invoke(previous, next);
        }

        private void RequireState(GameState required, string action)
        {
            if (_state != required)
            {
                throw new InvalidOperationException("No se puede " + action + " en estado " + _state + ".");
            }
        }
    }
}
