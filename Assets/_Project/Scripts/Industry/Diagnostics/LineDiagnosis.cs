using System;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;
using Retaguardia.Industry.Lines;

namespace Retaguardia.Industry.Diagnostics
{
    /// <summary>Causa raíz de lo que frena una línea, rastreada aguas arriba o aguas abajo.</summary>
    public enum RootCause : byte
    {
        /// <summary>Sin freno relevante.</summary>
        None = 0,

        /// <summary>Una línea trabaja a plena carga y no da abasto (o no absorbe lo que le llega).</summary>
        Capacity = 1,

        /// <summary>Ninguna línea fabrica el material, aunque hay utillaje que lo haría.</summary>
        NoProducer = 2,

        /// <summary>Solo lo fabrican puestos manuales.</summary>
        ManualOnly = 3,

        /// <summary>No se fabrica en Base Central: depende de entregas.</summary>
        External = 4,

        /// <summary>Corte de energía.</summary>
        Power = 5,

        /// <summary>Depósito lleno sin consumo que lo absorba.</summary>
        Storage = 6,

        /// <summary>Averías, repuestos, mantenimiento o desgaste.</summary>
        Maintenance = 7,

        /// <summary>Línea parada por orden del mando.</summary>
        Order = 8,

        /// <summary>Tope de existencias: demanda cubierta o tope del proveedor demasiado bajo.</summary>
        Target = 9,

        /// <summary>Utillaje sin autorización.</summary>
        Authorization = 10,

        /// <summary>Cambio de utillaje, reforma, investigación o calentamiento.</summary>
        Transient = 11,
    }

    /// <summary>Recomendación del diagnóstico. Las siete primeras, la prioridad de llenado y el grupo electrógeno tienen orden directa.</summary>
    public enum RemedyKind : byte
    {
        None = 0,

        /// <summary>Instalar máquinas en la línea.</summary>
        Expand = 1,

        /// <summary>Construir otra línea del tipo con el utillaje indicado.</summary>
        Build = 2,

        /// <summary>Montar otro utillaje.</summary>
        Retool = 3,

        /// <summary>Poner en marcha la línea.</summary>
        Start = 4,

        /// <summary>Elevar el tope de existencias.</summary>
        RaiseTarget = 5,

        /// <summary>Mantenimiento preventivo.</summary>
        Maintain = 6,

        /// <summary>Prioridad eléctrica alta.</summary>
        Priority = 7,

        /// <summary>Ampliar generación o reponer gasóleo (sin orden directa).</summary>
        Generation = 8,

        /// <summary>Dar salida al material o ampliar su depósito (sin orden directa).</summary>
        Storage = 9,

        /// <summary>Situación transitoria: esperar.</summary>
        Wait = 10,

        /// <summary>Prioridad de llenado alta para el artículo en su depósito compartido (orden de Intendencia).</summary>
        FillPriority = 11,

        /// <summary>Construir un grupo electrógeno que cubra la demanda que supera la red.</summary>
        Generator = 12,

        /// <summary>Obra de almacén (0.0.25): la ampliación no cabe en el depósito de uno de sus materiales.</summary>
        StorageWork = 13,
    }

    public enum DiagnosisSeverity : byte
    {
        /// <summary>A plena carga o frenos despreciables.</summary>
        Nominal = 0,

        /// <summary>Freno esperado: tope cubierto, parada ordenada, utillaje o calentamiento.</summary>
        Info = 1,

        /// <summary>Freno que cuesta al menos el 10 % de la capacidad.</summary>
        Warning = 2,

        /// <summary>Freno que cuesta al menos el 35 % de la capacidad.</summary>
        Critical = 3,
    }

    /// <summary>
    /// Ficha de diagnóstico de una línea automática (0.0.24): reparto de su capacidad en la
    /// última hora de campaña entre trabajo útil y cada freno (media móvil de una hora sobre
    /// muestras por ciclo de simulación), la entrada que la frena y, tras el análisis de cada
    /// minuto, el freno dominante, su causa raíz y la recomendación.
    /// </summary>
    public sealed class LineDiagnosis
    {
        public const int BrakeCount = 15;

        /// <summary>Entradas de receta con fracción propia (las demás cuentan como material sin artículo).</summary>
        public const int MaxInputs = 8;

        internal readonly double[] Shares = new double[BrakeCount];
        internal readonly double[] InputShares = new double[MaxInputs];
        internal readonly double[] Acc = new double[BrakeCount];
        internal readonly double[] AccInputs = new double[MaxInputs];

        /// <summary>Receta a la que se refieren las fracciones por entrada.</summary>
        internal RecipeDefinition Recipe;

        internal int AccTicks;

        /// <summary>
        /// Clave de enfriamiento de la orden de la dirección de producción y lo que la determina
        /// (0.0.91): se recompone solo si cambian el remedio, la línea a la que se aplica o el artículo.
        /// </summary>
        internal string OrderKey;
        internal RemedyKind OrderKeyRemedy;
        internal ProductionLine OrderKeyLine;
        internal int OrderKeyItem;

        internal LineDiagnosis(ProductionLine line)
        {
            Line = line;
            Recipe = line.Recipe;
        }

        public ProductionLine Line { get; internal set; }

        public string Key => Line.Key;

        /// <summary>Minutos de campaña observados (la media cubre los últimos 60).</summary>
        public int Minutes { get; internal set; }

        /// <summary>Último motivo de corte de energía observado.</summary>
        public PowerCut LastCut { get; internal set; }

        /// <summary>Fracción de la capacidad de la última hora en ese freno (None = trabajo útil).</summary>
        public double Share(LineBrake brake) => Shares[(int)brake];

        /// <summary>Fracción de la capacidad perdida porque esa entrada de la receta no alcanzaba.</summary>
        public double InputShare(int input) => input >= 0 && input < MaxInputs ? InputShares[input] : 0;

        /// <summary>Utilización: capacidad convertida en producción (0–1).</summary>
        public double Working => Shares[0];

        public double Lost => Math.Max(0, 1 - Shares[0]);

        // Resultado del análisis de cada minuto (estado derivado: no se guarda).

        public LineBrake Brake { get; internal set; }

        public double BrakeShare { get; internal set; }

        /// <summary>Artículo que frena (material, salida sin hueco, repuestos o tope); None si el freno no es un artículo.</summary>
        public ItemId BrakeItem { get; internal set; } = ItemId.None;

        public DiagnosisSeverity Severity { get; internal set; }

        public RootCause Root { get; internal set; }

        /// <summary>Línea donde está la causa raíz (la propia, un proveedor o un consumidor).</summary>
        public ProductionLine RootLine { get; internal set; }

        public ItemId RootItem { get; internal set; } = ItemId.None;

        /// <summary>Freno de la línea raíz.</summary>
        public LineBrake RootBrake { get; internal set; }

        public PowerCut RootCut { get; internal set; }

        /// <summary>La línea raíz no absorbe su entrada (capacidad aguas abajo) en vez de no cubrirla.</summary>
        public bool RootOutlet { get; internal set; }

        /// <summary>Por hora: material que falta (o que sobra, aguas abajo) del artículo raíz.</summary>
        public double RootGap { get; internal set; }

        /// <summary>
        /// Causa de almacén: qué impide entrar al artículo raíz (su propia capacidad, un límite de
        /// stock del mando o la instalación compartida llena de otras existencias).
        /// </summary>
        public RoomLimit RootRoom { get; internal set; }

        /// <summary>Instalación compartida sin espacio (solo con <see cref="RootRoom"/> = Facility).</summary>
        public string RootPlace { get; internal set; }

        /// <summary>Ocupación de la instalación compartida (0–1).</summary>
        public double RootFill { get; internal set; }

        /// <summary>Prioridad de llenado del artículo raíz en la instalación compartida.</summary>
        public FillPriority RootPriority { get; internal set; }

        public RemedyKind Remedy { get; internal set; }

        public ProductionLine RemedyLine { get; internal set; }

        public LineDefinition RemedyType { get; internal set; }

        public RecipeDefinition RemedyRecipe { get; internal set; }

        /// <summary>Grupo electrógeno a construir (<see cref="RemedyKind.Generator"/>).</summary>
        public GeneratorDefinition RemedyGenerator { get; internal set; }

        /// <summary>Obra de almacén a ordenar (<see cref="RemedyKind.StorageWork"/>).</summary>
        public UpgradeDefinition RemedyUpgrade { get; internal set; }

        /// <summary>Máquinas a instalar, nuevo tope o nivel de la obra de almacén.</summary>
        public double RemedyAmount { get; internal set; }

        /// <summary>
        /// Sin orden directa porque la obra no cabe en depósito: artículo cuyo almacén es menor que
        /// el coste de la siguiente máquina o de la nueva línea.
        /// </summary>
        public ItemId RemedyItem { get; internal set; } = ItemId.None;

        /// <summary>Líneas frenadas cuya causa raíz es la capacidad de esta.</summary>
        public int Constrains { get; internal set; }

        /// <summary>Es el cuello de botella de otras líneas.</summary>
        public bool Constraint => Constrains > 0;

        /// <summary>La recomendación tiene orden directa.</summary>
        public bool Executable => IsExecutable(Remedy);

        public static bool IsExecutable(RemedyKind kind) => (kind >= RemedyKind.Expand && kind <= RemedyKind.Priority) || kind >= RemedyKind.FillPriority;

        /// <summary>Recomendaciones que cuestan material de obra (ampliación, línea, grupo, almacén).</summary>
        public static bool IsWork(RemedyKind kind) => kind == RemedyKind.Expand || kind == RemedyKind.Build || kind == RemedyKind.Generator || kind == RemedyKind.StorageWork;

        internal void ClearAnalysis()
        {
            Brake = LineBrake.None;
            BrakeShare = 0;
            BrakeItem = ItemId.None;
            Severity = DiagnosisSeverity.Nominal;
            ClearRoot();
            Constrains = 0;
        }

        internal void ClearRoot()
        {
            Root = RootCause.None;
            RootLine = null;
            RootItem = ItemId.None;
            RootBrake = LineBrake.None;
            RootCut = PowerCut.None;
            RootOutlet = false;
            RootGap = 0;
            RootRoom = RoomLimit.None;
            RootPlace = null;
            RootFill = 0;
            RootPriority = FillPriority.Normal;
            Remedy = RemedyKind.None;
            RemedyLine = null;
            RemedyType = null;
            RemedyRecipe = null;
            RemedyGenerator = null;
            RemedyUpgrade = null;
            RemedyAmount = 0;
            RemedyItem = ItemId.None;
        }

        internal void ResetHistory()
        {
            Array.Clear(Shares, 0, BrakeCount);
            Array.Clear(InputShares, 0, MaxInputs);
            Array.Clear(Acc, 0, BrakeCount);
            Array.Clear(AccInputs, 0, MaxInputs);
            AccTicks = 0;
            Minutes = 0;
            LastCut = PowerCut.None;
            Recipe = Line.Recipe;
        }

        public override string ToString() => Line.Callsign;
    }

    /// <summary>Recurso que frena líneas, agregado para la clasificación de cuellos de botella.</summary>
    public sealed class ResourceBrake
    {
        /// <summary>Material (repuestos incluidos), hueco de salida, energía u otra causa.</summary>
        public LineBrake Brake { get; internal set; }

        public ItemId Item { get; internal set; } = ItemId.None;

        /// <summary>Líneas cuyo freno dominante es este recurso.</summary>
        public int Lines { get; internal set; }

        /// <summary>Capacidad perdida en líneas equivalentes (suma de fracciones).</summary>
        public double Lost { get; internal set; }

        /// <summary>La línea más frenada: su causa raíz y su recomendación valen para el recurso.</summary>
        public LineDiagnosis Worst { get; internal set; }

        /// <summary>Identidad estable del recurso (freno y artículo).</summary>
        public int Key => KeyOf(Brake, Item);

        public static int KeyOf(LineBrake brake, ItemId item) => (int)brake * 4096 + (item.IsValid ? item.Index + 1 : 0);

        /// <summary>El recurso de una línea: los repuestos cuentan como material.</summary>
        public static LineBrake GroupOf(LineBrake brake) => brake == LineBrake.Parts ? LineBrake.Material : brake;

        /// <summary>Frenos que no son problema: demanda cubierta o parada ordenada.</summary>
        public static bool IsBenign(LineBrake brake) => brake == LineBrake.None || brake == LineBrake.Target || brake == LineBrake.Off;
    }
}
