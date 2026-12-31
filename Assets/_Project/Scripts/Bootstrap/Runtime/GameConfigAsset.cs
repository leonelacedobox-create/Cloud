using Retaguardia.Core;
using Retaguardia.Core.Timing;
using UnityEngine;

namespace Retaguardia.Bootstrap
{
    /// <summary>
    /// Configuración del núcleo editable desde el Inspector. Es solo un contenedor de
    /// datos: se traduce a <see cref="GameConfig"/> (C# puro) al arrancar. Si existe un
    /// recurso en <c>Resources/Retaguardia/GameConfig</c>, el host lo carga
    /// automáticamente; si no, se usan los valores por defecto del núcleo.
    /// </summary>
    [CreateAssetMenu(fileName = "GameConfig", menuName = "Retaguardia/Configuración del núcleo", order = 0)]
    public sealed class GameConfigAsset : ScriptableObject
    {
        public const string ResourcesPath = "Retaguardia/GameConfig";

        [Header("Reloj de simulación")]
        [Tooltip("Ciclos de simulación por segundo. Resolución temporal del juego.")]
        [Range(TickEngine.MinTicksPerSecond, TickEngine.MaxTicksPerSecond)]
        [SerializeField] private int ticksPerSecond = 10;

        [Tooltip("Máximo de ciclos por cuadro antes de descartar el exceso.")]
        [Min(1)]
        [SerializeField] private int maxTicksPerFrame = 40;

        [Tooltip("Tiempo real máximo aceptado por cuadro (s). El exceso se recorta.")]
        [Range(0.02f, 5f)]
        [SerializeField] private float maxFrameDeltaSeconds = 0.25f;

        [SerializeField] private SimSpeed initialSpeed = SimSpeed.X1;

        [Header("Determinismo")]
        [Tooltip("Semilla raíz de todos los flujos de azar.")]
        [SerializeField] private long seed = unchecked((long)GameConfig.DefaultSeed);

        [Header("Calendario de campaña")]
        [Tooltip("Segundos de campaña por segundo de simulación (60 = 1 s real a x1 equivale a 1 min).")]
        [Min(1)]
        [SerializeField] private int campaignSecondsPerSimSecond = 60;

        [Min(0)]
        [SerializeField] private int campaignStartDay = 0;

        [Range(0, 23)]
        [SerializeField] private int campaignStartHour = 6;

        [Range(0, 59)]
        [SerializeField] private int campaignStartMinute = 0;

        [Range(0, 20)]
        [SerializeField] private int dawnHour = 6;

        [Range(2, 22)]
        [SerializeField] private int duskHour = 19;

        [Header("Registro de radio")]
        [Min(16)]
        [SerializeField] private int logCapacity = 1024;

        [Tooltip("Ciclos durante los que un parte idéntico consecutivo se consolida (0 = nunca).")]
        [Min(0)]
        [SerializeField] private int logCoalesceWindowTicks = 50;

        [Header("Campaña")]
        [Tooltip("Incidentes tácticos aleatorios del Centro de Operaciones Tácticas.")]
        [SerializeField] private bool randomIncidents = true;

        [Tooltip("Tiempo cambiante en el teatro de operaciones (0.0.81). Desactivado, el tiempo se queda en su estado inicial.")]
        [SerializeField] private bool dynamicWeather = true;

        [Header("Diagnóstico")]
        [SerializeField] private bool profileSystems = true;

        public GameConfig ToConfig()
        {
            return new GameConfig
            {
                TicksPerSecond = ticksPerSecond,
                MaxTicksPerFrame = maxTicksPerFrame,
                MaxFrameDeltaSeconds = maxFrameDeltaSeconds,
                InitialSpeed = initialSpeed,
                Seed = unchecked((ulong)seed),
                CampaignSecondsPerSimSecond = campaignSecondsPerSimSecond,
                CampaignStartDay = campaignStartDay,
                CampaignStartHour = campaignStartHour,
                CampaignStartMinute = campaignStartMinute,
                DawnHour = dawnHour,
                DuskHour = duskHour,
                LogCapacity = logCapacity,
                LogCoalesceWindowTicks = logCoalesceWindowTicks,
                ProfileSystems = profileSystems,
                RandomIncidents = randomIncidents,
                DynamicWeather = dynamicWeather,
            };
        }

        private void OnValidate()
        {
            var errors = ToConfig().Validate();
            for (int i = 0; i < errors.Count; i++)
            {
                Debug.LogWarning("[RETAGUARDIA] " + name + ": " + errors[i], this);
            }
        }
    }
}
