using System;
using System.Globalization;
using System.IO;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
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

        [Header("Telemetría (solo lectura)")]
        [SerializeField] private string state;
        [SerializeField] private string campaignTime;
        [SerializeField] private string dayPhase;
        [SerializeField] private long tick;
        [SerializeField] private long droppedTicks;
        [SerializeField] private float tickCostMs;
        [SerializeField] private string transcriptPath;

        private SimSpeed _appliedSpeed;
        private TextWriterLogSink _transcript;
        private UnityConsoleLogSink _consoleSink;
        private bool _faultReported;

        public static GameManagerHost Instance { get; private set; }

        /// <summary>Núcleo en ejecución (null antes de Awake o tras el cierre).</summary>
        public GameManager Game { get; private set; }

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

            GameCatalog catalog;
            try
            {
                catalog = GameCatalog.Load(new ResourcesCatalogSource());
            }
            catch (CatalogException ex)
            {
                Debug.LogError("[RETAGUARDIA] " + ex.Message);
                enabled = false;
                return;
            }

            Game = GameComposition.CreateGame(config, null, catalog);
            _consoleSink = new UnityConsoleLogSink(consoleMinimumPrecedence);
            Game.Log.AddSink(_consoleSink);
            OpenTranscript();

            Game.Start();
            _appliedSpeed = Game.Speed;
            speed = _appliedSpeed;
            RefreshTelemetry();
        }

        private void Update()
        {
            if (Game == null)
            {
                return;
            }

            _consoleSink.MinimumPrecedence = consoleMinimumPrecedence;

            // Cambio de cadencia desde el Inspector.
            if (speed != _appliedSpeed)
            {
                Game.SetSpeed(speed);
            }

            Game.Update(Time.unscaledDeltaTime);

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

        private void OnApplicationQuit()
        {
            ShutdownGame();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                ShutdownGame();
                Instance = null;
            }
        }

        private GameConfig ResolveConfig()
        {
            GameConfigAsset asset = configAsset != null ? configAsset : Resources.Load<GameConfigAsset>(GameConfigAsset.ResourcesPath);
            return asset != null ? asset.ToConfig() : new GameConfig();
        }

        private void OpenTranscript()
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
                Game.Log.AddSink(_transcript);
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
        }
    }
}
