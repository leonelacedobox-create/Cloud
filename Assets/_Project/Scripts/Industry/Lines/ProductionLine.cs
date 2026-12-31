using System;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Industry.Lines
{
    public enum LineStatus
    {
        /// <summary>Ciclo en curso con todas las máquinas cargadas.</summary>
        Running = 0,

        /// <summary>Ciclo en curso con parte de las máquinas (material para menos de N).</summary>
        Partial = 1,

        /// <summary>Sin material para cargar ni una máquina.</summary>
        Starved = 2,

        /// <summary>Sin hueco para la salida principal.</summary>
        OutputBlocked = 3,

        /// <summary>Existencias de la salida principal en el tope fijado: en espera, sin fallo.</summary>
        AtTarget = 4,

        /// <summary>Cambio de utillaje en curso.</summary>
        Retooling = 5,

        /// <summary>Parada por orden del mando.</summary>
        Off = 6,

        /// <summary>Utillaje montado sin autorización del Alto Mando.</summary>
        Locked = 7,

        /// <summary>Parada de seguridad tras un accidente: investigación en curso.</summary>
        SafetyHold = 8,

        /// <summary>Sin energía: apagón, deslastre por sobrecarga o grupos sin combustible.</summary>
        NoPower = 9,

        /// <summary>Mantenimiento preventivo en curso.</summary>
        Maintenance = 10,

        /// <summary>Averiada: en reparación o esperando repuestos.</summary>
        Broken = 11,

        /// <summary>Parada por reforma de su planta (0.0.21).</summary>
        Refit = 12,
    }

    /// <summary>Prioridad eléctrica: decide qué líneas se cortan primero ante una sobrecarga.</summary>
    public enum PowerPriority
    {
        Low = 0,
        Normal = 1,
        High = 2,
    }

    /// <summary>Motivo de un corte de energía en una línea.</summary>
    public enum PowerCut
    {
        None = 0,

        /// <summary>Disyuntor general abierto por sobrecarga: solo la barra de prioridad ALTA queda en servicio.</summary>
        Blackout = 1,

        /// <summary>Desconectada por el cuadro de deslastre automático.</summary>
        Shed = 2,

        /// <summary>Capacidad insuficiente para la barra prioritaria (grupos sin combustible o parados).</summary>
        NoCapacity = 3,

        /// <summary>Régimen de racionamiento de gasóleo: los grupos no alimentan su prioridad (0.0.22).</summary>
        Rationed = 4,
    }

    /// <summary>
    /// Línea automática construida en Base Central. Ejecuta en continuo la receta montada con
    /// <see cref="Machines"/> máquinas en paralelo: al empezar el ciclo retira las entradas de las
    /// máquinas que puede cargar y al completarlo entrega sus salidas.
    /// </summary>
    public sealed class ProductionLine
    {
        /// <summary>
        /// Segundos de simulación (minutos de campaña) seguidos sin cargar un ciclo antes de
        /// informar por radio. Una línea alimentada justo alterna marcha y espera sin generar partes.
        /// </summary>
        public const double StallReportSeconds = 20;

        internal ProductionLine(LineDefinition definition, int serial, RecipeDefinition recipe)
        {
            Definition = definition;
            Serial = serial;
            Recipe = recipe;
            Machines = 1;
            Enabled = true;
            TargetStock = double.PositiveInfinity;
            Heat = definition.HasHeat ? 0 : 1;
            MaintenancePolicy = definition.HasWear ? LineDefinition.DefaultMaintenancePolicy : 0;
            Callsign = definition.Abbreviation + "-" + serial.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        public LineDefinition Definition { get; }

        /// <summary>Número de línea dentro de su tipo (PRN-1, PRN-2...).</summary>
        public int Serial { get; }

        private string _key;

        /// <summary>Clave persistente de la línea ("line.press#1"). Tipo y número no cambian: se compone una vez (0.0.81).</summary>
        public string Key => _key ?? (_key = Definition.Id + "#" + Serial.ToString(System.Globalization.CultureInfo.InvariantCulture));

        /// <summary>Indicativo de radio ("PRN-1").</summary>
        public string Callsign { get; }

        public RecipeDefinition Recipe { get; internal set; }

        public int Machines { get; internal set; }

        public bool Enabled { get; internal set; }

        /// <summary>Tope de existencias de la salida principal; infinito = sin tope.</summary>
        public double TargetStock { get; internal set; }

        public bool HasTarget => !double.IsPositiveInfinity(TargetStock);

        /// <summary>
        /// Tope fijado por la dirección de producción (0.0.25, topes de equilibrio); NaN si ninguno.
        /// Cualquier otra orden que cambie el tope (mando, utillaje, diagnóstico) lo devuelve al mando.
        /// </summary>
        public double DirectedTargetValue { get; internal set; } = double.NaN;

        /// <summary>El tope vigente es el de equilibrio de la dirección de producción (o lo ha abierto ella durante un acopio).</summary>
        public bool DirectedTarget => !double.IsNaN(DirectedTargetValue) && TargetStock.Equals(DirectedTargetValue);

        /// <summary>Hay un ciclo cargado (en curso o en pausa por orden de parada).</summary>
        public bool Running { get; internal set; }

        /// <summary>Máquinas cargadas en el ciclo en curso.</summary>
        public int ActiveMachines { get; internal set; }

        /// <summary>Segundos base acumulados del ciclo en curso (la cadencia los acelera).</summary>
        public double ProgressSeconds { get; internal set; }

        /// <summary>Segundos de cambio de utillaje pendientes.</summary>
        public double RetoolRemaining { get; internal set; }

        /// <summary>Ciclos completados (de toda la línea, no por máquina).</summary>
        public long CyclesCompleted { get; internal set; }

        /// <summary>Unidades de salida principal entregadas en toda la campaña.</summary>
        public double Produced { get; internal set; }

        /// <summary>Ciclos de máquina completados (suma de máquinas cargadas en cada ciclo).</summary>
        public long MachineCycles { get; internal set; }

        /// <summary>Unidades rechazadas en banco de pruebas en toda la campaña.</summary>
        public double Rejected { get; internal set; }

        /// <summary>Salida principal perdida al entregar con el almacén lleno (merma).</summary>
        public double Spilled { get; internal set; }

        /// <summary>Salida principal perdida en accidentes (lote destruido).</summary>
        public double Lost { get; internal set; }

        /// <summary>Accidentes sufridos por la línea en toda la campaña.</summary>
        public int Incidents { get; internal set; }

        /// <summary>Segundos de parada de seguridad pendientes tras un accidente.</summary>
        public double SafetyRemaining { get; internal set; }

        /// <summary>Riesgo vigente de accidente por máquina y ciclo (catálogo × obras × polvorín).</summary>
        public double IncidentRisk { get; internal set; }

        /// <summary>Multiplicador vigente del riesgo por saturación del polvorín.</summary>
        public double HazardFactor { get; internal set; } = 1;

        /// <summary>Prioridad eléctrica fijada por el mando (guardada).</summary>
        public PowerPriority Priority { get; internal set; } = PowerPriority.Normal;

        /// <summary>La red alimenta la línea en este ciclo (lo decide la red antes que las líneas).</summary>
        public bool Powered { get; internal set; } = true;

        /// <summary>Motivo del corte vigente.</summary>
        public PowerCut Cut { get; internal set; }

        /// <summary>
        /// Potencia que pide la línea a la red: máquinas cargadas × kW con un ciclo en curso (en
        /// marcha o congelado por corte), salvo parada, cambio de utillaje o investigación.
        /// </summary>
        public double LoadKw => Enabled && Running && RetoolRemaining <= 0 && SafetyRemaining <= 0 && !Refitting ? ActiveMachines * KwPerMachine : 0;

        /// <summary>Potencia por máquina con las reformas de planta vigentes.</summary>
        public double KwPerMachine => Definition.PowerKw * PowerFactor;

        /// <summary>Factor de consumo eléctrico de las reformas de planta (1 sin reformas).</summary>
        public double PowerFactor { get; internal set; } = 1;

        /// <summary>Plazas de máquina sobre el catálogo que conceden las reformas de planta.</summary>
        public int ExtraMachines { get; internal set; }

        /// <summary>Máquinas que admite la línea: catálogo más reformas de planta.</summary>
        public int MaxMachines => Definition.MaxMachines + ExtraMachines;

        /// <summary>La planta de la línea está en reforma: no carga, no avanza y no pide potencia.</summary>
        public bool Refitting { get; internal set; }

        /// <summary>Avance de la investigación de seguridad en [0, 1].</summary>
        public double SafetyProgress => Definition.SafetyHoldSeconds > 0 ? 1 - Math.Min(1, SafetyRemaining / Definition.SafetyHoldSeconds) : 1;

        /// <summary>Desgaste de la maquinaria en [0, 1] (guardado).</summary>
        public double Wear { get; internal set; }

        /// <summary>Umbral de mantenimiento automático (0 = solo por orden del mando; guardado).</summary>
        public double MaintenancePolicy { get; internal set; }

        /// <summary>Mantenimiento preventivo ordenado para el término del ciclo en curso.</summary>
        public bool MaintenanceOrdered { get; internal set; }

        /// <summary>Línea averiada: no carga ciclos hasta concluir la reparación.</summary>
        public bool Broken { get; internal set; }

        /// <summary>Minutos pendientes de mantenimiento o reparación (repuestos ya consumidos).</summary>
        public double ServiceRemaining { get; internal set; }

        /// <summary>Duración total del mantenimiento o reparación en curso.</summary>
        public double ServiceTotal { get; internal set; }

        /// <summary>Averías sufridas en toda la campaña.</summary>
        public int Breakdowns { get; internal set; }

        /// <summary>Mantenimientos preventivos completados.</summary>
        public int Maintenances { get; internal set; }

        /// <summary>Repuestos consumidos por la línea.</summary>
        public double PartsUsed { get; internal set; }

        /// <summary>Ya se informó de la falta de repuestos en el episodio en curso.</summary>
        public bool PartsShortReported { get; internal set; }

        /// <summary>Riesgo vigente de avería por máquina y ciclo (catálogo × obras × curva de desgaste).</summary>
        public double BreakdownRisk { get; internal set; }

        /// <summary>Fracción de cadencia por desgaste (1 hasta el 50 %, 0,7 al 100 %).</summary>
        public double WearFactor => Definition.HasWear ? LineDefinition.WearSpeed(Wear) : 1;

        public bool InService => ServiceRemaining > 0;

        /// <summary>Avance del mantenimiento o reparación en curso en [0, 1].</summary>
        public double ServiceProgress => ServiceTotal > 0 ? 1 - Math.Min(1, ServiceRemaining / ServiceTotal) : 0;

        /// <summary>Repuestos que pide el siguiente servicio (preventivo o reparación).</summary>
        public int PartsForService => Definition.MaintenancePartsFor(Machines) * (Broken ? LineDefinition.RepairPartsFactor : 1);

        /// <summary>Fracción de rechazo arrastrada al lote siguiente (menos de una unidad).</summary>
        public double RejectCarry { get; internal set; }

        /// <summary>Fracción de rechazo vigente (catálogo × obras de banco de pruebas).</summary>
        public double RejectFraction { get; internal set; }

        /// <summary>Segundos seguidos sin poder cargar un ciclo (falta de material, espacio o autorización).</summary>
        public double StalledSeconds { get; internal set; }

        /// <summary>La detención en curso ya se ha comunicado por radio.</summary>
        public bool StallReported { get; internal set; }

        public LineStatus Status { get; internal set; } = LineStatus.Starved;

        /// <summary>Detalle del estado ("FALTA 200 PISTONES", "TOPE DE 5000 ALCANZADO").</summary>
        public string Detail { get; internal set; } = string.Empty;

        /// <summary>
        /// Qué limitó las máquinas cargadas en el último arranque de ciclo o qué impidió arrancarlo
        /// (0.0.24): material, hueco de salida o tope; None con todas las máquinas cargadas (guardado).
        /// </summary>
        public Diagnostics.LineBrake LoadLimit { get; internal set; }

        /// <summary>Entrada de la receta que limitó la carga: la más escasa (−1 si no fue material; guardado).</summary>
        public int LimitInput { get; internal set; } = -1;

        /// <summary>Código del detalle vigente (qué falta, tope, motivo): el texto solo se recompone si cambia.</summary>
        internal long StatusCode = -1;

        /// <summary>Último texto compuesto por estado y su código (caché sin basura al alternar estados).</summary>
        internal readonly string[] Texts = new string[StatusCount];

        internal readonly long[] TextCodes = new long[StatusCount];

        /// <summary>Estados de línea (tamaño de las cachés de texto por estado).</summary>
        internal const int StatusCount = 13;

        /// <summary>
        /// Textos «FALTA …» de <see cref="StarvedRecipe"/>, uno por máscara de entradas que faltan
        /// (0.0.81). Según llegan las entradas, la línea alterna entre lo que le falta, y el texto
        /// depende solo de la receta y de la máscara. Va ligado a la receta y no se guarda.
        /// </summary>
        internal string[] StarvedTexts;

        internal RecipeDefinition StarvedRecipe;

        /// <summary>Invalida los textos (cambio de utillaje o de tope).</summary>
        internal void ResetText()
        {
            StatusCode = -1;
            Array.Clear(Texts, 0, Texts.Length);
        }

        public bool RecipeUnlocked { get; internal set; } = true;

        /// <summary>Temperatura de hornos o reactores en [0, 1] (1 = régimen; siempre 1 sin calor).</summary>
        public double Heat { get; internal set; }

        /// <summary>Fracción de cadencia por temperatura: 25% en frío, 100% en régimen.</summary>
        public double HeatFactor => Definition.HasHeat ? LineDefinition.ColdSpeed + (1 - LineDefinition.ColdSpeed) * Heat : 1;

        /// <summary>Hornos o reactores por debajo de régimen.</summary>
        public bool WarmingUp => Definition.HasHeat && Heat < 1 - 1e-9;

        public double SpeedFactor { get; internal set; } = 1;

        public double YieldFactor { get; internal set; } = 1;

        /// <summary>Avance del ciclo en curso en [0, 1].</summary>
        public double Progress => Running ? Math.Min(1, ProgressSeconds / Recipe.Seconds) : 0;

        /// <summary>Avance del cambio de utillaje en [0, 1].</summary>
        public double RetoolProgress => Definition.RetoolSeconds > 0 ? 1 - Math.Min(1, RetoolRemaining / Definition.RetoolSeconds) : 1;

        public double EffectiveCycleSeconds => SpeedFactor > 0 ? Recipe.Seconds / (SpeedFactor * WearFactor) : double.PositiveInfinity;

        /// <summary>Salida principal de un ciclo con todas las máquinas.</summary>
        public double OutputPerCycle => Recipe.Outputs[0].Amount * YieldFactor * Machines;

        /// <summary>Capacidad nominal en unidades de salida principal por hora de campaña (60 s de simulación).</summary>
        public double NominalPerHour => SpeedFactor > 0 ? OutputPerCycle * 60.0 / EffectiveCycleSeconds : 0;

        public bool CanExpand => Machines < MaxMachines;

        public bool IsProducing => Status == LineStatus.Running || Status == LineStatus.Partial;

        /// <summary>Órdenes de la cola de fabricación por prioridad (guardadas).</summary>
        internal readonly System.Collections.Generic.List<QueueEntry> QueueEntries = new System.Collections.Generic.List<QueueEntry>(LineQueue.MaxEntries);

        public System.Collections.Generic.IReadOnlyList<QueueEntry> Queue => QueueEntries;

        public bool HasQueue => QueueEntries.Count > 0;

        /// <summary>Índice de la orden vigente (−1 = ninguna; guardado).</summary>
        public int QueueActive { get; internal set; } = -1;

        public QueueEntry ActiveEntry => QueueActive >= 0 && QueueActive < QueueEntries.Count ? QueueEntries[QueueActive] : null;

        /// <summary>
        /// Utillaje permanente al que vuelve la línea al agotarse la cola (el montado al abrirla o el
        /// ordenado por el mando mientras la cola opera); null sin cola (guardado).
        /// </summary>
        public RecipeDefinition StandingRecipe { get; internal set; }

        /// <summary>Cambios de utillaje ordenados por la cola.</summary>
        public long QueueSwitches { get; internal set; }

        /// <summary>Lotes de fabricación cumplidos.</summary>
        public int LotsCompleted { get; internal set; }

        public override string ToString() => Callsign;
    }
}
