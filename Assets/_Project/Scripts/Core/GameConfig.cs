using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Timing;

namespace Retaguardia.Core
{
    /// <summary>
    /// Parámetros del núcleo de simulación. Objeto de datos en C# puro: en Unity se
    /// rellena desde un ScriptableObject (<c>GameConfigAsset</c>); sin cabeza, desde código
    /// o línea de comandos. El <see cref="GameManager"/> trabaja sobre una copia
    /// congelada: tras el arranque ningún parámetro puede cambiar.
    /// </summary>
    public sealed class GameConfig
    {
        /// <summary>Semilla raíz por defecto ("RETAGUAR" en ASCII).</summary>
        public const ulong DefaultSeed = 0x5245544147554152UL;

        private bool _frozen;
        private int _ticksPerSecond = 10;
        private int _maxTicksPerFrame = 40;
        private double _maxFrameDeltaSeconds = 0.25;
        private ulong _seed = DefaultSeed;
        private int _campaignSecondsPerSimSecond = 60;
        private int _campaignStartDay;
        private int _campaignStartHour = 6;
        private int _campaignStartMinute;
        private int _dawnHour = 6;
        private int _duskHour = 19;
        private int _logCapacity = 1024;
        private int _logCoalesceWindowTicks = 50;
        private bool _profileSystems = true;
        private SimSpeed _initialSpeed = SimSpeed.X1;
        private bool _randomIncidents = true;
        private bool _dynamicWeather = true;
        private double _frameBudgetMs;
        private string _scenario = string.Empty;

        /// <summary>Ciclos de simulación por segundo (resolución temporal). Por defecto 10.</summary>
        public int TicksPerSecond { get => _ticksPerSecond; set { ThrowIfFrozen(); _ticksPerSecond = value; } }

        /// <summary>Máximo de ciclos por cuadro antes de descartar (anti espiral de recuperación).</summary>
        public int MaxTicksPerFrame { get => _maxTicksPerFrame; set { ThrowIfFrozen(); _maxTicksPerFrame = value; } }

        /// <summary>Tiempo real máximo aceptado por cuadro; el exceso se recorta.</summary>
        public double MaxFrameDeltaSeconds { get => _maxFrameDeltaSeconds; set { ThrowIfFrozen(); _maxFrameDeltaSeconds = value; } }

        /// <summary>Semilla raíz de todos los flujos de azar.</summary>
        public ulong Seed { get => _seed; set { ThrowIfFrozen(); _seed = value; } }

        /// <summary>Escala temporal: segundos de campaña por segundo de simulación. Por defecto 60 (1 s = 1 min).</summary>
        public int CampaignSecondsPerSimSecond { get => _campaignSecondsPerSimSecond; set { ThrowIfFrozen(); _campaignSecondsPerSimSecond = value; } }

        public int CampaignStartDay { get => _campaignStartDay; set { ThrowIfFrozen(); _campaignStartDay = value; } }

        public int CampaignStartHour { get => _campaignStartHour; set { ThrowIfFrozen(); _campaignStartHour = value; } }

        public int CampaignStartMinute { get => _campaignStartMinute; set { ThrowIfFrozen(); _campaignStartMinute = value; } }

        public int DawnHour { get => _dawnHour; set { ThrowIfFrozen(); _dawnHour = value; } }

        public int DuskHour { get => _duskHour; set { ThrowIfFrozen(); _duskHour = value; } }

        /// <summary>Partes de radio retenidos en memoria.</summary>
        public int LogCapacity { get => _logCapacity; set { ThrowIfFrozen(); _logCapacity = value; } }

        /// <summary>Ventana (ciclos) para consolidar partes idénticos consecutivos. 0 la desactiva.</summary>
        public int LogCoalesceWindowTicks { get => _logCoalesceWindowTicks; set { ThrowIfFrozen(); _logCoalesceWindowTicks = value; } }

        /// <summary>Medir el coste por subsistema y ciclo.</summary>
        public bool ProfileSystems { get => _profileSystems; set { ThrowIfFrozen(); _profileSystems = value; } }

        /// <summary>Cadencia al iniciar operaciones.</summary>
        public SimSpeed InitialSpeed { get => _initialSpeed; set { ThrowIfFrozen(); _initialSpeed = value; } }

        /// <summary>
        /// Incidentes tácticos aleatorios del Centro de Operaciones Tácticas (0.0.66). Por defecto activados; sin ellos el
        /// centro no abre incidentes nuevos (los abiertos siguen hasta su plazo).
        /// </summary>
        public bool RandomIncidents { get => _randomIncidents; set { ThrowIfFrozen(); _randomIncidents = value; } }

        /// <summary>
        /// Tiempo cambiante en el teatro de operaciones (0.0.81). Por defecto activado; sin él el tiempo se queda en el
        /// estado inicial del catálogo, sin efectos, como en las pruebas que aíslan otro subsistema.
        /// </summary>
        public bool DynamicWeather { get => _dynamicWeather; set { ThrowIfFrozen(); _dynamicWeather = value; } }

        /// <summary>
        /// 0.0.79: presupuesto inicial de tiempo real de simulación por cuadro, en milisegundos (0 = sin presupuesto). El
        /// host lo ajusta en marcha desde AJUSTES DE MANDO · RENDIMIENTO.
        /// </summary>
        public double FrameBudgetMs { get => _frameBudgetMs; set { ThrowIfFrozen(); _frameBudgetMs = value; } }

        /// <summary>
        /// Escenario de campaña (0.0.95, identificador de scenarios.json). Vacío: el de referencia, pendiente de que el mando
        /// lo confirme en la apertura. Fijado: la campaña nace con ese escenario ya confirmado (repliegue, campaña nueva).
        /// Una partida cargada conserva el suyo, sea cual sea este valor.
        /// </summary>
        public string Scenario { get => _scenario; set { ThrowIfFrozen(); _scenario = value ?? string.Empty; } }

        public bool IsFrozen => _frozen;

        public CampaignTime CampaignStart => CampaignTime.FromComponents(_campaignStartDay, _campaignStartHour, _campaignStartMinute);

        /// <summary>Impide cualquier modificación posterior. Devuelve la propia instancia.</summary>
        public GameConfig Freeze()
        {
            _frozen = true;
            return this;
        }

        /// <summary>Copia editable (no congelada).</summary>
        public GameConfig Clone()
        {
            var copy = (GameConfig)MemberwiseClone();
            copy._frozen = false;
            return copy;
        }

        /// <summary>Lista de errores de validación (vacía si la configuración es válida).</summary>
        public IReadOnlyList<string> Validate()
        {
            var errors = new List<string>();
            if (_ticksPerSecond < TickEngine.MinTicksPerSecond || _ticksPerSecond > TickEngine.MaxTicksPerSecond)
            {
                errors.Add("TicksPerSecond fuera de rango [" + TickEngine.MinTicksPerSecond + ", " + TickEngine.MaxTicksPerSecond + "].");
            }

            if (_maxTicksPerFrame < 1 || _maxTicksPerFrame > 100000)
            {
                errors.Add("MaxTicksPerFrame fuera de rango [1, 100000].");
            }

            if (double.IsNaN(_maxFrameDeltaSeconds) || _maxFrameDeltaSeconds <= 0 || _maxFrameDeltaSeconds > 60)
            {
                errors.Add("MaxFrameDeltaSeconds fuera de rango (0, 60].");
            }

            if (double.IsNaN(_frameBudgetMs) || _frameBudgetMs < 0 || _frameBudgetMs > 1000)
            {
                errors.Add("FrameBudgetMs fuera de rango [0, 1000].");
            }

            if (_campaignSecondsPerSimSecond < 1 || _campaignSecondsPerSimSecond > CampaignTime.SecondsPerDay)
            {
                errors.Add("CampaignSecondsPerSimSecond fuera de rango [1, 86400].");
            }

            if (_campaignStartDay < 0)
            {
                errors.Add("CampaignStartDay no puede ser negativo.");
            }

            if (_campaignStartHour < 0 || _campaignStartHour > 23)
            {
                errors.Add("CampaignStartHour fuera de rango [0, 23].");
            }

            if (_campaignStartMinute < 0 || _campaignStartMinute > 59)
            {
                errors.Add("CampaignStartMinute fuera de rango [0, 59].");
            }

            if (_dawnHour < 0 || _duskHour > 22 || _duskHour < _dawnHour + 2)
            {
                errors.Add("DawnHour/DuskHour inválidos: se requiere 0 <= amanecer, amanecer + 2 <= crepúsculo <= 22.");
            }

            if (_logCapacity < MilitaryLog.MinCapacity || _logCapacity > MilitaryLog.MaxCapacity)
            {
                errors.Add("LogCapacity fuera de rango [" + MilitaryLog.MinCapacity + ", " + MilitaryLog.MaxCapacity + "].");
            }

            if (_logCoalesceWindowTicks < 0)
            {
                errors.Add("LogCoalesceWindowTicks no puede ser negativo.");
            }

            if (!_initialSpeed.IsDefined())
            {
                errors.Add("InitialSpeed no definida.");
            }

            return errors;
        }

        public void EnsureValid()
        {
            IReadOnlyList<string> errors = Validate();
            if (errors.Count > 0)
            {
                throw new ArgumentException("Configuración inválida: " + string.Join(" ", errors));
            }
        }

        /// <summary>Semilla en 16 dígitos hexadecimales, sin prefijo (formato de radio).</summary>
        public string SeedHex => _seed.ToString("X16", CultureInfo.InvariantCulture);

        private void ThrowIfFrozen()
        {
            if (_frozen)
            {
                throw new InvalidOperationException("La configuración está congelada: el núcleo ya está en marcha.");
            }
        }
    }
}
