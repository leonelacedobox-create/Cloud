using System;
using System.Globalization;
using System.IO;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.SaveSystem;
using Retaguardia.SaveSystem.Instruction;
using Retaguardia.SaveSystem.Settings;
using Unity.Profiling;
using UnityEngine;

namespace Retaguardia.Bootstrap
{
    /// <summary>
    /// Host de Unity del núcleo. Única pieza con MonoBehaviour en el arranque: crea el
    /// <see cref="GameManager"/> mediante <see cref="GameComposition"/>, conecta los destinos
    /// de radio (consola de Unity y transcripción en disco), entrega el tiempo real de
    /// cada cuadro y cierra operaciones al salir.
    ///
    /// Se instancia solo antes de cargar la primera escena si ninguna escena trae uno, de
    /// modo que basta con pulsar Play en cualquier escena. Persiste entre escenas.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public sealed class GameManagerHost : MonoBehaviour
    {
        private const string TranscriptFolder = "RadioLogs";
        private const string SettingsFolder = "Settings";

        /// <summary>Carpeta de exportación de hojas de campaña (0.0.83), junto a la de partidas.</summary>
        private const string ExportFolder = "Exports";

        /// <summary>Segundos reales sin cambios antes de archivar los ajustes.</summary>
        private const float SettingsSaveDelay = 0.75f;
        private const int TranscriptsKept = 10;

        [Tooltip("Configuración del núcleo. Si se deja vacío se busca Resources/" + GameConfigAsset.ResourcesPath + ".")]
        [SerializeField] private GameConfigAsset configAsset = null;

        [Header("Control de reloj")]
        [Tooltip("Cadencia de simulación. Editable en Play Mode.")]
        [SerializeField] private SimSpeed speed = SimSpeed.X1;

        [Header("Radio")]
        [SerializeField] private Precedence consoleMinimumPrecedence = Precedence.Routine;

        [Tooltip("Escribir la transcripción de radio en persistentDataPath/" + TranscriptFolder + ".")]
        [SerializeField] private bool writeTranscript = true;

        [Header("Archivo de campaña")]
        [Tooltip("Cargar save.json al arrancar (con progreso fuera de línea).")]
        [SerializeField] private bool loadOnStart = true;

        [Tooltip("Segundos reales entre autoguardados (0 = desactivado).")]
        [SerializeField] private float autosaveIntervalSeconds = 60f;

        [Tooltip("Horas máximas de ausencia que se simulan al cargar si el ajuste LÍMITE DE AUSENCIA no se lee.")]
        [SerializeField] private float offlineCapHours = 24f;

        [Tooltip("Milisegundos reales por cuadro que se dedican a recuperar la ausencia (0.0.92).")]
        [SerializeField] private float offlineFrameBudgetMs = 12f;

        [Header("Telemetría (solo lectura)")]
        [SerializeField] private string state;
        [SerializeField] private string campaignTime;
        [SerializeField] private string dayPhase;
        [SerializeField] private long tick;
        [SerializeField] private long droppedTicks;
        [SerializeField] private float tickCostMs;

        private float _lastFocusSave = -1000f;
        [SerializeField] private string transcriptPath;
        [SerializeField] private string savePath;
        [SerializeField] private string settingsPath;
        [SerializeField] private string lastSave;

        private SimSpeed _appliedSpeed;

        /// <summary>Cadencia que la campaña toma al fijar su escenario (0.0.95).</summary>
        private SimSpeed _speedBeforeScenario = SimSpeed.X1;
        private TextWriterLogSink _transcript;
        private UnityConsoleLogSink _consoleSink;
        private bool _faultReported;
        private int _settingsSeen = -1;
        private ProfilerRecorder _gcAllocated;
        private long _gcAllocatedTotal;
        private int _performanceSeen = -1;
        private GameManager _performanceGame;
        private float _settingsChangedAt;
        private bool _focusPaused;
        private SimSpeed _speedBeforeFocus = SimSpeed.X1;
        private GameCatalog _catalog;
        private SaveGameService _saves;
        private OfflineCatchUp _catchUp;
        private readonly System.Diagnostics.Stopwatch _catchUpWatch = new System.Diagnostics.Stopwatch();

        public static GameManagerHost Instance { get; private set; }

        /// <summary>Núcleo en ejecución (null antes de Awake o tras el cierre).</summary>
        public GameManager Game { get; private set; }

        /// <summary>Servicio de archivo de campaña (guardado manual, autoguardado, carga).</summary>
        public SaveGameService Saves => _saves;

        /// <summary>Carpeta de exportación de códigos de campaña (0.0.83).</summary>
        public CampaignFileStore Exports { get; private set; }

        /// <summary>Resultado del último repliegue estratégico intentado en la sesión (0.0.60).</summary>
        public RegroupOutcome LastRegroup { get; private set; }

        /// <summary>Resultado de la carga inicial (null si se empezó campaña nueva sin archivo).</summary>
        public LoadOutcome LastLoad { get; private set; }

        /// <summary>
        /// Recuperación de la ausencia en curso (0.0.92): mientras no es null la campaña no corre por tiempo real, no se
        /// archiva y la consola muestra el avance del cómputo en lugar de aceptar órdenes.
        /// </summary>
        public OfflineCatchUp CatchUp => _catchUp;

        public bool CatchingUp => _catchUp != null;

        /// <summary>Parte de ausencia de la carga de esta sesión (null si no hubo carga con ausencia).</summary>
        public OfflineReport Absence => LastLoad != null && ReferenceEquals(LastLoad.Game, Game) ? LastLoad.Offline : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            // Necesario con "Enter Play Mode Options" sin recarga de dominio.
            Instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureHost()
        {
            if (Instance != null || FindAnyObjectByType<GameManagerHost>() != null)
            {
                return;
            }

            var go = new GameObject("[" + GameVersion.Codename + "] GameManagerHost");
            go.AddComponent<GameManagerHost>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            // Juego incremental: la simulación continúa con la ventana sin foco.
            Application.runInBackground = true;

            GameConfig config = ResolveConfig();
            config.InitialSpeed = speed;

            try
            {
                _catalog = GameCatalog.Load(new ResourcesCatalogSource());
            }
            catch (CatalogException ex)
            {
                Debug.LogError("[RETAGUARDIA] " + ex.Message);
                enabled = false;
                return;
            }

            // 0.0.71: ajustes de mando antes de la campaña (transcripción, autoguardado y velocidad al abrir).
            Settings = new CommandSettings(_catalog.Settings);
            var settingsStorage = new FileSaveStorage(Path.Combine(Application.persistentDataPath, SettingsFolder));
            settingsPath = settingsStorage.PathOf(SettingsService.Slot);
            SettingsStore = new SettingsService(settingsStorage, Settings);
            try
            {
                SettingsStore.Load();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Debug.LogWarning("[RETAGUARDIA] Archivo de ajustes no disponible: " + ex.Message);
            }

            // 0.0.76: avance de la instrucción inicial, en la carpeta de los ajustes y fuera de la campaña.
            InstructionRecord = new InstructionRecord();
            InstructionStore = new InstructionService(settingsStorage, InstructionRecord, _catalog.InitialInstruction);
            try
            {
                InstructionStore.Load();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Debug.LogWarning("[RETAGUARDIA] Archivo de instrucción no disponible: " + ex.Message);
            }

            writeTranscript = Settings.GetBool(SettingIds.Transcript);
            _settingsSeen = Settings.Revision;

            _consoleSink = new UnityConsoleLogSink(consoleMinimumPrecedence);
            var options = new SaveOptions
            {
                AutosaveIntervalSeconds = Settings.GetChoiceNumber(SettingIds.Autosave, autosaveIntervalSeconds),
                DeferOfflineProgress = true,
            };
            ApplyAbsenceSettings(options);
            var storage = new FileSaveStorage(Path.Combine(Application.persistentDataPath, "Saves"));
            savePath = storage.PathOf(options.Slot);
            _saves = new SaveGameService(storage, options);

            // 0.0.92: la pausa por pérdida de foco no es una orden del mando; se archiva la velocidad anterior a ella.
            _saves.SpeedProbe = g => _focusPaused && g.Speed == SimSpeed.Paused ? _speedBeforeFocus : g.Speed;

            // Recarga de comprobación de la auditoría de carga (0.0.93): núcleo gemelo sin consola, transcripción ni sondas.
            _saves.AuditFactory = cfg => GameComposition.CreateGame(cfg, null, _catalog);
            Exports = new CampaignFileStore(Path.Combine(Application.persistentDataPath, ExportFolder));

            if (loadOnStart)
            {
                LastLoad = _saves.Load(CreateUnstartedGame, config);
                if (LastLoad.Game != null)
                {
                    Game = LastLoad.Game;
                    _catchUp = LastLoad.PendingOffline;
                }
                else if (LastLoad.Status == LoadStatus.Failed)
                {
                    Debug.LogWarning("[RETAGUARDIA] Archivo de campaña ilegible: " + LastLoad.Error);
                }
            }

            if (Game == null)
            {
                Game = CreateUnstartedGame(config);
                Game.Start();
                if (LastLoad != null && LastLoad.Status == LoadStatus.Failed)
                {
                    Game.Log.Immediate(LogChannel.System, SaveGameService.Callsign,
                        "ARCHIVO DE CAMPAÑA ILEGIBLE. APARTADO COMO " + Path.GetFileName(LastLoad.QuarantinedAs ?? "?") + ". NUEVA CAMPAÑA");
                }
            }

            if (_catchUp == null)
            {
                ApplyOpenSpeed();

                // 0.0.95: una campaña sin ningún ciclo espera en pausa a que el mando elija su escenario.
                HoldForScenario();
            }
            else
            {
                // 0.0.92: la ausencia se computa por tramos en los cuadros siguientes; la velocidad se aplica al cerrarla.
                Game.Log.Routine(LogChannel.System, OfflineProgress.Callsign, "CÓMPUTO DE AUSENCIA EN CURSO: "
                    + NumberFormatter.FormatDuration(_catchUp.TotalTicks / (double)Game.Config.TicksPerSecond) + " POR RECUPERAR");
            }

            Game.Log.Immediate(LogChannel.System, SettingsService.Callsign, SettingsStore.Report());
            if (InstructionStore.Warnings.Count > 0)
            {
                Game.Log.Immediate(LogChannel.System, SettingsService.Callsign, string.Join(" ", InstructionStore.Warnings));
            }
            _appliedSpeed = Game.Speed;
            speed = _appliedSpeed;
            RefreshTelemetry();
        }

        /// <summary>Catálogo de diseño cargado al arrancar (0.0.72: la consola lee de aquí la red de audio).</summary>
        public GameCatalog Catalog => _catalog;

        /// <summary>Ajustes de mando de la consola (0.0.71), cargados del archivo de ajustes antes que la campaña.</summary>
        public CommandSettings Settings { get; private set; }

        public SettingsService SettingsStore { get; private set; }

        /// <summary>Avance de la instrucción inicial (0.0.76).</summary>
        public InstructionRecord InstructionRecord { get; private set; }

        public InstructionService InstructionStore { get; private set; }

        /// <summary>Archiva el avance de la instrucción si cambió (lo llama la consola al anotar un paso, y al salir).</summary>
        public void SaveInstruction()
        {
            if (InstructionStore == null || !InstructionRecord.Dirty) return;
            try
            {
                InstructionStore.Save();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                InstructionRecord.MarkSaved();
                Debug.LogWarning("[RETAGUARDIA] Avance de la instrucción no archivado: " + ex.Message);
            }
        }

        /// <summary>La simulación está en pausa porque la ventana perdió el foco (ajuste PAUSA SIN FOCO).</summary>
        public bool FocusPaused => _focusPaused;

        /// <summary>Régimen y límite de ausencia de los ajustes (0.0.92) sobre las opciones del archivo.</summary>
        private void ApplyAbsenceSettings(SaveOptions options)
        {
            string regime = Settings.GetText(SettingIds.AbsenceRegime);
            options.OfflineRegime = string.IsNullOrEmpty(regime) ? OfflineProgress.Full : regime;
            options.OfflineCapHours = Settings.GetChoiceNumber(SettingIds.AbsenceCap, offlineCapHours);
        }

        /// <summary>
        /// Avanza la recuperación de la ausencia con el presupuesto de tiempo real del cuadro, seis minutos de campaña cada vez;
        /// al terminar da el parte, aplica la velocidad al abrir (salvo alto: la campaña queda en pausa) y archiva.
        /// </summary>
        private void AdvanceCatchUp()
        {
            _catchUpWatch.Restart();
            double budget = Math.Max(1.0, offlineFrameBudgetMs);
            long step = 6L * Game.Config.TicksPerSecond;
            bool done = _catchUp.Done;
            while (!done && _catchUpWatch.Elapsed.TotalMilliseconds < budget) done = _catchUp.Advance(step);
            _catchUpWatch.Stop();
            if (!done) return;
            FinishCatchUp();
        }

        private void FinishCatchUp()
        {
            OfflineReport report = LastLoad.FinishOffline();
            _catchUp = null;
            if (report == null || !report.Halted) ApplyOpenSpeed();
            if (!Application.isFocused && Settings.GetBool(SettingIds.FocusPause) && Game.State == GameState.Running && Game.Speed != SimSpeed.Paused)
            {
                // Recuperación cerrada con la ventana sin foco: rige la PAUSA SIN FOCO como si se acabara de perder.
                _speedBeforeFocus = Game.Speed;
                _focusPaused = true;
                Game.SetSpeed(SimSpeed.Paused);
            }

            _appliedSpeed = speed = Game.Speed;
            if (Game.State == GameState.Running) _saves.Save(Game, SaveReason.Autosave);
        }

        private void ApplyOpenSpeed()
        {
            switch (Settings.GetText(SettingIds.OpenSpeed))
            {
                case "last":
                    // 0.0.92: LA DEL ARCHIVO restaura la velocidad del mando archivada con la campaña.
                    SaveHeader header = LastLoad != null && ReferenceEquals(LastLoad.Game, Game) ? LastLoad.Header : null;
                    if (header != null && header.Speed.HasValue) Game.SetSpeed(header.Speed.Value);
                    break;
                case "pause": Game.SetSpeed(SimSpeed.Paused); break;
                case "x1": Game.SetSpeed(SimSpeed.X1); break;
                case "x2": Game.SetSpeed(SimSpeed.X2); break;
                case "x4": Game.SetSpeed(SimSpeed.X4); break;
            }
        }

        /// <summary>Lo que el anfitrión aplica de los ajustes al cambiar: autoguardado y transcripción; y su archivo diferido.</summary>
        private void UpdateSettings()
        {
            if (Settings == null) return;
            if (Settings.Revision != _settingsSeen)
            {
                _settingsSeen = Settings.Revision;
                _settingsChangedAt = Time.unscaledTime;
                _saves.Options.AutosaveIntervalSeconds = Settings.GetChoiceNumber(SettingIds.Autosave, autosaveIntervalSeconds);
                ApplyAbsenceSettings(_saves.Options);
                bool transcript = Settings.GetBool(SettingIds.Transcript);
                if (transcript != writeTranscript)
                {
                    writeTranscript = transcript;
                    if (!transcript) CloseTranscript();
                    else if (_transcript == null && Game != null) OpenTranscript(Game);
                }

                if (!Settings.GetBool(SettingIds.FocusPause) && _focusPaused) _focusPaused = false;
            }

            if (Settings.Dirty && Time.unscaledTime - _settingsChangedAt >= SettingsSaveDelay) SaveSettings();
        }

        private void SaveSettings()
        {
            try
            {
                SettingsStore.Save(Time.unscaledTime);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // Sin disco para los ajustes: rigen en la sesión; se reintenta con el próximo cambio.
                Settings.MarkSaved();
                Debug.LogWarning("[RETAGUARDIA] Ajustes no archivados: " + ex.Message);
            }
        }

        private void CloseTranscript()
        {
            if (_transcript == null) return;
            Game?.Log.RemoveSink(_transcript);
            _transcript.Dispose();
            _transcript = null;
            transcriptPath = string.Empty;
        }

        /// <summary>Guarda la campaña ahora (orden manual del jugador).</summary>
        [ContextMenu("Guardar campaña ahora")]
        public bool SaveNow()
        {
            return Game != null && _saves != null && _catchUp == null && _saves.Save(Game, SaveReason.Manual);
        }

        /// <summary>
        /// Confirma el repliegue estratégico (0.0.60): si la solicitud sigue en plazo, cierra la campaña en curso,
        /// abre la siguiente con su legado (hoja de servicios y expedientes de doctrina) y la archiva en el mismo
        /// archivo de campaña. Devuelve si se ejecutó; si no, el motivo en texto de parte y la campaña en curso sigue.
        /// </summary>
        public bool Regroup(out string detail) => Regroup(null, out detail);

        /// <summary>Como <see cref="Regroup(out string)"/>, con el escenario de la campaña siguiente (0.0.95; nulo: el mismo).</summary>
        public bool Regroup(string nextScenario, out string detail)
        {
            detail = "REPLIEGUE NO DISPONIBLE";
            if (Game == null || _saves == null || Game.State != GameState.Running) return false;
            GameManager closed = Game;
            RegroupOutcome outcome = RegroupService.Execute(closed, CreateUnstartedGame, nextScenario);
            detail = outcome.Detail;
            LastRegroup = outcome;
            if (!outcome.Executed) return false;

            // La campaña cerrada se retira sin cerrar la transcripción, que pasa a la nueva.
            closed.Shutdown();
            if (_transcript != null) closed.Log.RemoveSink(_transcript);
            closed.Log.RemoveSink(_consoleSink);
            Game = outcome.Game;
            LastLoad = null;
            _faultReported = false;
            _appliedSpeed = Game.Speed;
            speed = _appliedSpeed;
            _saves.Save(Game, SaveReason.Regroup);
            RefreshTelemetry();
            return true;
        }

        /// <summary>
        /// Importa una partida examinada (0.0.83): el servicio aparta la campaña en curso en la ranura previa, carga la
        /// importada sin cómputo de ausencia y la escribe en la ranura principal; aquí se retira la anterior y la consola se
        /// rehace sobre la nueva. Devuelve si se ejecutó; si no, el motivo en texto de parte y la campaña en curso sigue.
        /// </summary>
        public bool Import(TransferPreview preview, out string detail)
        {
            detail = "IMPORTACIÓN NO DISPONIBLE";
            if (Game == null || _saves == null || Game.State != GameState.Running) return false;
            GameManager closed = Game;
            GameManager created = null;
            ImportOutcome outcome = _saves.Import(closed, preview, cfg => created = CreateUnstartedGame(cfg), closed.Config);
            detail = outcome.Detail;
            if (!outcome.Executed)
            {
                // El núcleo que no llegó a arrancar suelta la consola y la transcripción.
                if (created != null)
                {
                    created.Log.RemoveSink(_consoleSink);
                    if (_transcript != null) created.Log.RemoveSink(_transcript);
                }

                return false;
            }

            closed.Shutdown();
            if (_transcript != null) closed.Log.RemoveSink(_transcript);
            closed.Log.RemoveSink(_consoleSink);
            Game = outcome.Game;
            LastLoad = outcome.Load;
            LastRegroup = null;
            _faultReported = false;
            _appliedSpeed = Game.Speed;
            speed = _appliedSpeed;
            RefreshTelemetry();
            return true;
        }

        /// <summary>La campaña recién abierta espera en pausa la elección de su escenario (0.0.95).</summary>
        public bool AwaitingScenario { get; private set; }

        private void HoldForScenario()
        {
            AwaitingScenario = ScenarioService.Awaiting(Game);
            if (!AwaitingScenario) return;
            _speedBeforeScenario = Game.Speed == SimSpeed.Paused ? SimSpeed.X1 : Game.Speed;
            if (Settings.GetText(SettingIds.OpenSpeed) == "pause") _speedBeforeScenario = SimSpeed.Paused;
            Game.SetSpeed(SimSpeed.Paused);
            _appliedSpeed = speed = Game.Speed;
        }

        /// <summary>
        /// Fija el escenario de la campaña que espera la elección (0.0.95), corre su primer ciclo, aplica la velocidad al abrir
        /// y la archiva. Devuelve si quedó fijado; si no, el motivo en texto de parte.
        /// </summary>
        public bool ConfirmScenario(string scenarioId, out string detail)
        {
            detail = "SIN ELECCIÓN DE ESCENARIO PENDIENTE";
            if (!AwaitingScenario || Game == null || _saves == null) return false;
            if (!ScenarioService.Confirm(Game, scenarioId, out detail)) return false;
            AwaitingScenario = false;
            Game.SetSpeed(_speedBeforeScenario);
            _appliedSpeed = speed = Game.Speed;
            _saves.Save(Game, SaveReason.Autosave);
            RefreshTelemetry();
            return true;
        }

        /// <summary>
        /// Campaña nueva por orden del mando (0.0.95): aparta la campaña en curso en la ranura previa (si no puede, no sigue),
        /// abre una campaña 1 sin legado con el escenario elegido y una semilla nueva, y la archiva en la ranura principal.
        /// </summary>
        public bool NewCampaign(string scenarioId, out string detail)
        {
            detail = "CAMPAÑA NUEVA NO DISPONIBLE";
            if (Game == null || _saves == null || Game.State != GameState.Running || _catchUp != null) return false;
            ScenarioDefinition scenario;
            if (!CampaignService.Check(Game, scenarioId, out scenario, out detail)) return false;
            GameManager closed = Game;
            string stash;
            if (!_saves.StashPrevious(closed, out stash))
            {
                detail = "CAMPAÑA NUEVA CANCELADA: " + stash + ". NADA HA CAMBIADO";
                return false;
            }

            NewCampaignOutcome outcome = CampaignService.Execute(closed, CreateUnstartedGame, scenarioId);
            detail = outcome.Detail;
            if (!outcome.Executed) return false;
            closed.Shutdown();
            if (_transcript != null) closed.Log.RemoveSink(_transcript);
            closed.Log.RemoveSink(_consoleSink);
            Game = outcome.Game;
            Game.Log.Priority(LogChannel.System, SaveGameService.Callsign, "CAMPAÑA NUEVA CON EL ESCENARIO " + scenario.Name
                + ". LA CAMPAÑA ANTERIOR QUEDA APARTADA EN LA RANURA PREVIA (" + stash + ")");
            LastLoad = null;
            LastRegroup = null;
            AwaitingScenario = false;
            _faultReported = false;
            _appliedSpeed = speed = Game.Speed;
            _saves.Save(Game, SaveReason.NewCampaign);
            detail = "CAMPAÑA NUEVA CON EL ESCENARIO " + scenario.Name + ". ANTERIOR APARTADA (" + stash + ")";
            RefreshTelemetry();
            return true;
        }

        /// <summary>Borra el archivo de campaña (la sesión en curso sigue; se volverá a guardar).</summary>
        [ContextMenu("Borrar archivo de campaña")]
        public void DeleteSave()
        {
            _saves?.DeleteSave();
        }

        private GameManager CreateUnstartedGame(GameConfig config)
        {
            GameManager game = GameComposition.CreateGame(config, null, _catalog);
            game.Log.AddSink(_consoleSink);
            AttachProbes(game);
            if (_transcript == null)
            {
                OpenTranscript(game);
            }
            else
            {
                game.Log.AddSink(_transcript);
            }

            return game;
        }

        /// <summary>
        /// 0.0.79: sondas del monitor de rendimiento. La memoria asignada por cuadro sale del contador del perfilador de
        /// Unity cuando el reproductor lo ofrece (acumulado aquí cuadro a cuadro); sin él, el parte lo dice. Las
        /// recolecciones salen del recolector de .NET.
        /// </summary>
        private readonly HeapWatch _heapWatch = new HeapWatch();

        private void AttachProbes(GameManager game)
        {
            if (!_gcAllocated.Valid)
            {
                try
                {
                    _gcAllocated = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
                }
                catch (Exception)
                {
                    _gcAllocated = default;
                }
            }

            game.Performance.AllocationProbe = _gcAllocated.Valid ? (Func<long>)(() => _gcAllocatedTotal) : null;
            game.Performance.CollectionProbe = () => GC.CollectionCount(0);

            // 0.0.90: la memoria retenida se vigila durante toda la sesión, a través de repliegues y cargas.
            game.Performance.HeapProbe = () => GC.GetTotalMemory(false);
            game.Performance.FullCollectionProbe = () => GC.CollectionCount(GC.MaxGeneration);
            game.Performance.Heap = _heapWatch;
        }

        /// <summary>0.0.79: lo que los ajustes de RENDIMIENTO fijan en el núcleo, al cambiar los ajustes o el núcleo.</summary>
        private void ApplyPerformanceSettings()
        {
            if (Settings == null || Game == null) return;
            if (Settings.Revision == _performanceSeen && ReferenceEquals(Game, _performanceGame)) return;
            _performanceSeen = Settings.Revision;
            _performanceGame = Game;
            PerformanceSettings.Apply(Settings, Game);
        }

        private void Update()
        {
            if (Game == null)
            {
                return;
            }

            if (_gcAllocated.Valid) _gcAllocatedTotal += _gcAllocated.LastValue;
            ApplyPerformanceSettings();

            _consoleSink.MinimumPrecedence = consoleMinimumPrecedence;

            // Cambio de cadencia desde el Inspector.
            if (speed != _appliedSpeed)
            {
                Game.SetSpeed(speed);
            }

            // 0.0.95: mientras se elige el escenario la campaña no corre; la cadencia pedida se aplica al confirmar.
            if (AwaitingScenario)
            {
                if (!ScenarioService.Awaiting(Game))
                {
                    AwaitingScenario = false;
                }
                else if (Game.Speed != SimSpeed.Paused)
                {
                    _speedBeforeScenario = Game.Speed;
                    Game.SetSpeed(SimSpeed.Paused);
                }
            }

            UpdateSettings();
            if (_catchUp != null)
            {
                // 0.0.92: durante la recuperación la campaña solo avanza por el cómputo de la ausencia y no se archiva: si
                // el proceso se cierra a medias, el archivo sigue siendo el de antes y la próxima carga la recomputa.
                AdvanceCatchUp();
            }
            else
            {
                Game.Update(Time.unscaledDeltaTime);
                _saves.Update(Game, Time.unscaledDeltaTime);
            }

            // El núcleo puede cambiar la cadencia por sí mismo (p. ej. pausa por falla).
            _appliedSpeed = Game.Speed;
            speed = _appliedSpeed;

            if (Game.State == GameState.Faulted && !_faultReported)
            {
                _faultReported = true;
                Debug.LogException(Game.LastFault, this);
            }

            RefreshTelemetry();
        }

        private void OnApplicationPause(bool paused)
        {
            // Móvil y suspensión del sistema: archivar antes de perder el proceso.
            if (paused && Game != null && Game.State == GameState.Running && _catchUp == null)
            {
                _saves.Save(Game, SaveReason.Suspend);
            }
        }

        private void OnApplicationFocus(bool focused)
        {
            // Escritorio: al perder el foco se archiva (como mucho una vez cada 30 s reales).
            // La simulación sigue en segundo plano (runInBackground).
            if (!focused && Game != null && Game.State == GameState.Running && _catchUp == null && Time.unscaledTime - _lastFocusSave > 30f)
            {
                _lastFocusSave = Time.unscaledTime;
                _saves.Save(Game, SaveReason.Suspend);
            }

            // 0.0.71: PAUSA SIN FOCO. Se pausa al perder el foco y se vuelve a la velocidad anterior al recuperarlo, salvo
            // que el mando haya cambiado la velocidad entretanto.
            if (Game == null || Settings == null) return;
            if (_catchUp != null) return;
            if (!focused && Settings.GetBool(SettingIds.FocusPause) && Game.State == GameState.Running && Game.Speed != SimSpeed.Paused)
            {
                _speedBeforeFocus = Game.Speed;
                _focusPaused = true;
                Game.SetSpeed(SimSpeed.Paused);
                _appliedSpeed = speed = SimSpeed.Paused;
            }
            else if (focused && _focusPaused)
            {
                _focusPaused = false;
                if (Game.Speed == SimSpeed.Paused && Game.State == GameState.Running)
                {
                    Game.SetSpeed(_speedBeforeFocus);
                    _appliedSpeed = speed = _speedBeforeFocus;
                }
            }
        }

        private void OnApplicationQuit()
        {
            if (Settings != null && Settings.Dirty) SaveSettings();
            SaveInstruction();
            if (Game != null && Game.State == GameState.Running && _catchUp == null)
            {
                _saves.Save(Game, SaveReason.Shutdown);
            }

            ShutdownGame();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                ShutdownGame();
                Instance = null;
            }

            if (_gcAllocated.Valid) _gcAllocated.Dispose();
        }

        private GameConfig ResolveConfig()
        {
            GameConfigAsset asset = configAsset != null ? configAsset : Resources.Load<GameConfigAsset>(GameConfigAsset.ResourcesPath);
            return asset != null ? asset.ToConfig() : new GameConfig();
        }

        private void OpenTranscript(GameManager game)
        {
            if (!writeTranscript)
            {
                return;
            }

            try
            {
                string folder = Path.Combine(Application.persistentDataPath, TranscriptFolder);
                PruneTranscripts(folder);
                string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
                transcriptPath = Path.Combine(folder, "radio_" + stamp + ".log");
                _transcript = TextWriterLogSink.OpenTranscript(transcriptPath, "SESIÓN " + stamp);
                game.Log.AddSink(_transcript);
            }
            catch (Exception ex)
            {
                // La transcripción es auxiliar: su fallo no impide operar.
                Debug.LogWarning("[RETAGUARDIA] Transcripción de radio no disponible: " + ex.Message);
                _transcript = null;
                transcriptPath = string.Empty;
            }
        }

        private static void PruneTranscripts(string folder)
        {
            if (!Directory.Exists(folder))
            {
                return;
            }

            string[] files = Directory.GetFiles(folder, "radio_*.log");
            if (files.Length < TranscriptsKept)
            {
                return;
            }

            // Los nombres llevan fecha ordenable: el orden alfabético es cronológico.
            Array.Sort(files, StringComparer.Ordinal);
            for (int i = 0; i <= files.Length - TranscriptsKept; i++)
            {
                File.Delete(files[i]);
            }
        }

        private void ShutdownGame()
        {
            if (Game == null)
            {
                return;
            }

            Game.Shutdown();
            if (_transcript != null)
            {
                Game.Log.RemoveSink(_transcript);
                _transcript.Dispose();
                _transcript = null;
            }

            Game = null;
        }

        private void RefreshTelemetry()
        {
            state = Game.State.ToString();
            CampaignTime now = Game.CurrentTime;
            campaignTime = now.ToString();
            dayPhase = Game.Calendar.PhaseAt(now).ToLabel();
            tick = Game.Engine.CompletedTicks;
            droppedTicks = Game.Engine.DroppedTicks;
            tickCostMs = (float)Game.Systems.TotalAverageMs;
            lastSave = _saves != null && _saves.LastSaveUtc.HasValue
                ? _saves.LastSaveUtc.Value.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " (" + _saves.SaveCount + ")"
                : "—";
        }
    }
}
