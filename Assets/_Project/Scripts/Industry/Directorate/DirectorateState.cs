using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Industry.Diagnostics;
using Retaguardia.Industry.Lines;

namespace Retaguardia.Industry.Directorate
{
    /// <summary>Competencias que el mando puede delegar en la dirección de producción.</summary>
    public enum Delegation : byte
    {
        /// <summary>Órdenes sin obra derivadas del diagnóstico: utillaje, mantenimiento, prioridad eléctrica y de llenado.</summary>
        Orders = 0,

        /// <summary>Obras del diagnóstico (ampliar, construir, grupo electrógeno, almacén) con acopio de material.</summary>
        Works = 1,

        /// <summary>Topes de equilibrio de los productos intermedios según el consumo de las líneas.</summary>
        Balance = 2,
    }

    /// <summary>Clase de anotación del diario de la dirección.</summary>
    public enum DirectorateEntryKind : byte
    {
        Order = 0,
        Work = 1,
        Acopio = 2,
        Balance = 3,
        Coverage = 4,
        Refused = 5,
        Delegation = 6,

        /// <summary>Encargo de obra del mando (0.0.25).</summary>
        Commission = 7,
    }

    /// <summary>Anotación del diario de la dirección de producción.</summary>
    public sealed class DirectorateEntry
    {
        public DirectorateEntry(long minute, DirectorateEntryKind kind, string text)
        {
            Minute = minute;
            Kind = kind;
            Text = text ?? string.Empty;
        }

        /// <summary>Minuto de campaña de la dirección (desde su constitución).</summary>
        public long Minute { get; }

        public DirectorateEntryKind Kind { get; }

        public string Text { get; }
    }

    /// <summary>
    /// Dirección de producción de Base Central (0.0.25, cierre de la fase 2). El mando delega
    /// competencias y la dirección las ejerce cada 10 minutos de campaña sobre el diagnóstico:
    /// <list type="bullet">
    /// <item>ÓRDENES: utillaje, mantenimiento, prioridad eléctrica y de llenado de los recursos
    /// que frenan al menos un cuarto de línea (no pone en marcha lo que el mando paró ni toca
    /// los topes que fijó);</item>
    /// <item>OBRAS: la del cuello de botella principal sostenido media hora, una por hora como
    /// mucho; si no alcanza el material, ACOPIO: para las líneas que gastan lo que falta sin
    /// fabricarlo hasta reunirlo o hasta dos horas;</item>
    /// <item>EQUILIBRIO: tope de cada línea que transforma un producto intermedio igual a las horas
    /// de cobertura del consumo nominal de las líneas que lo usan (entre dos ciclos y el 90 % del
    /// depósito); la cobertura de un artículo se dobla cuando su tope frena a un consumidor y
    /// vuelve a la base tras 24 h sin hacerlo. La materia prima (líneas sin entradas) y lo que
    /// gestionan el taller y el racionamiento quedan fuera.</item>
    /// </list>
    /// Se guarda la delegación, el acopio en curso, las coberturas, contadores y el diario.
    /// </summary>
    public sealed class DirectorateState : ISaveParticipant, IStateHashContributor
    {
        public const string Callsign = "DIRECCIÓN DE PRODUCCIÓN";

        public const string Unlock = "unl.directorate";

        /// <summary>Minutos de campaña entre decisiones.</summary>
        public const int EvaluationMinutes = 10;

        /// <summary>Minutos mínimos entre obras.</summary>
        public const int WorkIntervalMinutes = 60;

        /// <summary>Minutos que debe sostenerse el cuello de botella principal para ordenar una obra.</summary>
        public const int SustainMinutes = 30;

        /// <summary>Plazo mínimo de un acopio (se alarga según el ritmo al que llega el material, hasta 6 h).</summary>
        public const int AcopioMinutes = 120;

        /// <summary>Plazo máximo de un acopio: si reunir el material lleva más, la obra se aplaza sin parar líneas.</summary>
        public const int MaxAcopioMinutes = 360;

        /// <summary>Plazo máximo del acopio de una obra encargada por el mando (min): el doble que el de las obras propias.</summary>
        public const int MaxCommissionAcopioMinutes = 720;

        /// <summary>Margen sobre el tiempo estimado de reunir el material al fijar el plazo del acopio.</summary>
        public const double AcopioMargin = 1.25;

        /// <summary>Ciclos que la dirección mantiene en cola en cada puesto manual que acopia material.</summary>
        public const int CrewCycles = 2;

        /// <summary>Minutos tras un acopio antes de abrir otro.</summary>
        public const int AcopioCooldownMinutes = 120;

        /// <summary>Minutos antes de repetir la misma orden sobre la misma línea.</summary>
        public const int OrderCooldownMinutes = 60;

        /// <summary>Minutos antes de volver a cambiar el utillaje de una línea.</summary>
        public const int RetoolCooldownMinutes = 360;

        /// <summary>Cobertura máxima a la que se eleva un artículo.</summary>
        public const double MaxCoverageHours = 16;

        /// <summary>Minutos sin frenar a un consumidor para que la cobertura elevada baje a la mitad.</summary>
        public const int CoverageDecayMinutes = 24 * 60;

        /// <summary>Fracción máxima del depósito del artículo para un tope de equilibrio.</summary>
        public const double MaxFill = 0.9;

        /// <summary>Ciclos completos a plena carga como tope mínimo.</summary>
        public const int MinCycles = 2;

        /// <summary>Anotaciones que guarda el diario.</summary>
        public const int JournalSize = 16;

        /// <summary>Horas de cobertura seleccionables.</summary>
        public static readonly double[] CoverageSteps = { 1, 2, 4, 8 };

        private readonly bool[] _delegations = new bool[3];
        private readonly List<DirectorateEntry> _journal = new List<DirectorateEntry>();
        private readonly SortedDictionary<string, long> _lastOrders = new SortedDictionary<string, long>(StringComparer.Ordinal);
        private readonly List<string> _paused = new List<string>();
        private double[] _coverage = Array.Empty<double>();
        private long[] _coverageAt = Array.Empty<long>();
        private int _crewKeyItem = -1;
        private string _crewKey = string.Empty;

        public DirectorateState()
        {
            CoverageHours = 2;
        }

        public static bool IsActive(SimulationContext context) => LineOrders.IsUnlocked(context, Unlock);

        public bool IsDelegated(Delegation d) => _delegations[(int)d];

        internal void SetDelegated(Delegation d, bool on)
        {
            _delegations[(int)d] = on;
            Revision++;
        }

        /// <summary>Alguna competencia delegada.</summary>
        public bool AnyDelegated => _delegations[0] || _delegations[1] || _delegations[2];

        /// <summary>Horas de cobertura base de los topes de equilibrio.</summary>
        public double CoverageHours { get; internal set; }

        /// <summary>Minutos de campaña desde la constitución de la dirección.</summary>
        public long Minute { get; internal set; }

        public long LastWorkMinute { get; internal set; } = long.MinValue / 2;

        public long AcopioEndedMinute { get; internal set; } = long.MinValue / 2;

        /// <summary>Se incrementa con cada cambio visible: firma de refresco del panel.</summary>
        public long Revision { get; internal set; }

        public IReadOnlyList<DirectorateEntry> Journal => _journal;

        // ---- Acopio en curso ----

        /// <summary>Obra para la que se acopia material (None: ningún acopio).</summary>
        public RemedyKind AcopioKind { get; internal set; }

        public bool AcopioActive => AcopioKind != RemedyKind.None;

        /// <summary>Línea a ampliar o tipo de línea a construir.</summary>
        public string AcopioTarget { get; internal set; }

        /// <summary>Utillaje de la línea a construir.</summary>
        public string AcopioRecipe { get; internal set; }

        /// <summary>Grupo electrógeno u obra de almacén.</summary>
        public string AcopioWork { get; internal set; }

        /// <summary>"AMPLIAR FUN-1 EN 1 MÁQUINA".</summary>
        public string AcopioText { get; internal set; } = string.Empty;

        public long AcopioSince { get; internal set; }

        /// <summary>Minuto de la dirección en que el acopio se abandona si no se ha reunido el material.</summary>
        public long AcopioDeadline { get; internal set; }

        /// <summary>Plazo del acopio en curso en minutos.</summary>
        public long AcopioMinutesAllowed => AcopioDeadline - AcopioSince;

        /// <summary>El acopio en curso es el de la obra encargada por el mando.</summary>
        public bool AcopioCommission { get; internal set; }

        // ---- Obra encargada por el mando ----

        /// <summary>Tipo de línea que el mando encarga construir (null: ningún encargo).</summary>
        public string CommissionType { get; internal set; }

        /// <summary>Utillaje de la línea encargada (null: el de serie).</summary>
        public string CommissionRecipe { get; internal set; }

        /// <summary>Minuto de la dirección en que se recibió el encargo.</summary>
        public long CommissionSince { get; internal set; }

        public bool HasCommission => CommissionType != null;

        /// <summary>Obras encargadas por el mando y levantadas por la dirección.</summary>
        public int CommissionsBuilt { get; internal set; }

        /// <summary>"CONSTRUIR TALLER DE FABRICACIÓN CON UTILLAJE …".</summary>
        public static string CommissionText(LineDefinition type, RecipeDefinition recipe)
        {
            return "CONSTRUIR " + type.Name + (recipe != null ? " CON UTILLAJE " + recipe.Name : string.Empty);
        }

        /// <summary>El mismo texto que <see cref="CommissionText"/>, compuesto en <paramref name="into"/> (0.0.96).</summary>
        public static TextComposer AddCommissionText(TextComposer into, LineDefinition type, RecipeDefinition recipe)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            into.Add("CONSTRUIR ").Add(type.Name);
            return recipe != null ? into.Add(" CON UTILLAJE ").Add(recipe.Name) : into;
        }

        internal void SetCommission(string type, string recipe)
        {
            CommissionType = type;
            CommissionRecipe = recipe;
            CommissionSince = Minute;
            Revision++;
        }

        internal void ClearCommission()
        {
            CommissionType = null;
            CommissionRecipe = null;
            CommissionSince = 0;
            Revision++;
        }

        /// <summary>Líneas paradas por el acopio (se reanudan al terminarlo).</summary>
        public IReadOnlyList<string> Paused => _paused;

        internal List<string> PausedList => _paused;

        /// <summary>Coste de la obra acopiada (derivado: se rehace tras cargar).</summary>
        public ItemBundle AcopioCost { get; internal set; }

        // ---- Contadores ----

        public int OrdersApplied { get; internal set; }

        public int WorksDone { get; internal set; }

        public int Acopios { get; internal set; }

        public int AcopiosCompleted { get; internal set; }

        public int AcopiosAbandoned { get; internal set; }

        /// <summary>Obras aplazadas sin abrir acopio: el material no se reúne en el plazo máximo.</summary>
        public int WorksDeferred { get; internal set; }

        /// <summary>Grupos electrógenos levantados (o acopiados) antes de una ampliación que la red no soportaba.</summary>
        public int PowerFirst { get; internal set; }

        /// <summary>Topes de equilibrio fijados o reajustados.</summary>
        public int TargetsSet { get; internal set; }

        public int CoverageRaises { get; internal set; }

        /// <summary>Cobertura vigente del artículo en horas (la base o la elevada).</summary>
        public double CoverageOf(ItemId item)
        {
            double raised = item.IsValid && item.Index < _coverage.Length ? _coverage[item.Index] : 0;
            return Math.Max(CoverageHours, raised);
        }

        /// <summary>Artículos con cobertura elevada sobre la base.</summary>
        public int RaisedCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _coverage.Length; i++)
                {
                    if (_coverage[i] > CoverageHours + 1e-9) n++;
                }

                return n;
            }
        }

        internal void EnsureItems(int count)
        {
            if (_coverage.Length >= count) return;
            Array.Resize(ref _coverage, count);
            Array.Resize(ref _coverageAt, count);
        }

        /// <summary>Dobla la cobertura del artículo (hasta 16 h); falso si ya está al máximo o se elevó hace menos de una hora.</summary>
        internal bool RaiseCoverage(ItemId item)
        {
            EnsureItems(item.Index + 1);
            double current = CoverageOf(item);
            if (current >= MaxCoverageHours - 1e-9) return false;
            if (_coverage[item.Index] > 0 && Minute - _coverageAt[item.Index] < 60) return false;
            _coverage[item.Index] = Math.Min(MaxCoverageHours, current * 2);
            _coverageAt[item.Index] = Minute;
            CoverageRaises++;
            Revision++;
            return true;
        }

        /// <summary>Notifica que el tope del artículo frena a un consumidor: el plazo de vuelta a la base se reinicia.</summary>
        internal void StillShort(ItemId item)
        {
            if (item.IsValid && item.Index < _coverageAt.Length && _coverage[item.Index] > 0) _coverageAt[item.Index] = Minute;
        }

        /// <summary>Coberturas elevadas que llevan 24 h sin frenar a nadie bajan a la mitad (hasta la base).</summary>
        internal void DecayCoverage()
        {
            for (int i = 0; i < _coverage.Length; i++)
            {
                if (_coverage[i] <= 0 || Minute - _coverageAt[i] < CoverageDecayMinutes) continue;
                double next = _coverage[i] / 2;
                _coverage[i] = next <= CoverageHours + 1e-9 ? 0 : next;
                _coverageAt[i] = Minute;
                Revision++;
            }
        }

        internal bool OrderCooling(string key, int minutes)
        {
            long at;
            return _lastOrders.TryGetValue(key, out at) && Minute - at < minutes;
        }

        internal void MarkOrder(string key) => _lastOrders[key] = Minute;

        /// <summary>
        /// Puestos a los que la reserva de repuestos manda cuadrillas y nota que los anota (0.0.96): se reutilizan en cada
        /// evaluación y no se guardan.
        /// </summary>
        internal readonly TextComposer CrewNames = new TextComposer();

        internal readonly TextComposer CrewText = new TextComposer();

        /// <summary>Clave del plazo de anotación de las cuadrillas de un artículo («crew|índice»), compuesta una vez (0.0.96).</summary>
        internal string CrewKey(ItemId item)
        {
            if (item.Index != _crewKeyItem)
            {
                _crewKeyItem = item.Index;
                _crewKey = "crew|" + item.Index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            return _crewKey;
        }

        internal void Note(DirectorateEntryKind kind, string text)
        {
            if (_journal.Count >= JournalSize) _journal.RemoveAt(0);
            _journal.Add(new DirectorateEntry(Minute, kind, text));
            Revision++;
        }

        internal void ClearAcopio()
        {
            AcopioKind = RemedyKind.None;
            AcopioTarget = null;
            AcopioRecipe = null;
            AcopioWork = null;
            AcopioText = string.Empty;
            AcopioCost = null;
            AcopioSince = 0;
            AcopioDeadline = 0;
            AcopioCommission = false;
            _paused.Clear();
            Revision++;
        }

        public string SaveKey => "ind.directorate";

        public JsonObject CaptureState()
        {
            var o = new JsonObject()
                .Set("orders", _delegations[0])
                .Set("works", _delegations[1])
                .Set("balance", _delegations[2])
                .Set("coverage", CoverageHours)
                .Set("minute", Minute)
                .Set("lastWork", LastWorkMinute)
                .Set("acopioEnded", AcopioEndedMinute)
                .Set("ordersApplied", OrdersApplied)
                .Set("worksDone", WorksDone)
                .Set("acopios", Acopios)
                .Set("acopiosDone", AcopiosCompleted)
                .Set("acopiosAbandoned", AcopiosAbandoned)
                .Set("targets", TargetsSet)
                .Set("raises", CoverageRaises)
                .Set("deferred", WorksDeferred)
                .Set("powerFirst", PowerFirst)
                .Set("commissions", CommissionsBuilt);
            if (HasCommission)
            {
                o.Set("commission", new JsonObject()
                    .Set("type", CommissionType)
                    .Set("recipe", CommissionRecipe)
                    .Set("since", CommissionSince));
            }
            if (AcopioActive)
            {
                var paused = new JsonArray();
                for (int i = 0; i < _paused.Count; i++) paused.Add(JsonValue.From(_paused[i]));
                o.Set("acopio", new JsonObject()
                    .Set("kind", (int)AcopioKind)
                    .Set("target", AcopioTarget)
                    .Set("recipe", AcopioRecipe)
                    .Set("work", AcopioWork)
                    .Set("text", AcopioText)
                    .Set("since", AcopioSince)
                    .Set("deadline", AcopioDeadline)
                    .Set("commission", AcopioCommission)
                    .Set("paused", paused));
            }

            var raised = new JsonArray();
            for (int i = 0; i < _coverage.Length; i++)
            {
                if (_coverage[i] <= 0) continue;
                raised.Add(new JsonObject().Set("item", i).Set("hours", _coverage[i]).Set("at", _coverageAt[i]));
            }

            o.Set("raised", raised);
            var orders = new JsonArray();
            foreach (KeyValuePair<string, long> kv in _lastOrders) orders.Add(new JsonObject().Set("key", kv.Key).Set("at", kv.Value));
            o.Set("lastOrders", orders);
            var journal = new JsonArray();
            for (int i = 0; i < _journal.Count; i++)
            {
                journal.Add(new JsonObject().Set("minute", _journal[i].Minute).Set("kind", (int)_journal[i].Kind).Set("text", _journal[i].Text));
            }

            o.Set("journal", journal);
            return o;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            _delegations[0] = state.GetBool("orders", false);
            _delegations[1] = state.GetBool("works", false);
            _delegations[2] = state.GetBool("balance", false);
            double coverage = state.GetDouble("coverage", 2);
            CoverageHours = Array.IndexOf(CoverageSteps, coverage) >= 0 ? coverage : 2;
            Minute = Math.Max(0, state.GetLong("minute", 0));
            LastWorkMinute = state.GetLong("lastWork", long.MinValue / 2);
            AcopioEndedMinute = state.GetLong("acopioEnded", long.MinValue / 2);
            OrdersApplied = Math.Max(0, state.GetInt("ordersApplied", 0));
            WorksDone = Math.Max(0, state.GetInt("worksDone", 0));
            Acopios = Math.Max(0, state.GetInt("acopios", 0));
            AcopiosCompleted = Math.Max(0, state.GetInt("acopiosDone", 0));
            AcopiosAbandoned = Math.Max(0, state.GetInt("acopiosAbandoned", 0));
            TargetsSet = Math.Max(0, state.GetInt("targets", 0));
            CoverageRaises = Math.Max(0, state.GetInt("raises", 0));
            WorksDeferred = Math.Max(0, state.GetInt("deferred", 0));
            PowerFirst = Math.Max(0, state.GetInt("powerFirst", 0));
            CommissionsBuilt = Math.Max(0, state.GetInt("commissions", 0));
            CommissionType = null;
            CommissionRecipe = null;
            CommissionSince = 0;
            JsonValue commission;
            if (state.TryGet("commission", out commission) && commission.Type == JsonType.Object)
            {
                JsonObject c = commission.AsObject();
                CommissionType = c.GetString("type", null);
                if (string.IsNullOrEmpty(CommissionType)) CommissionType = null;
                CommissionRecipe = CommissionType != null ? c.GetString("recipe", null) : null;
                CommissionSince = CommissionType != null ? Math.Min(Minute, c.GetLong("since", Minute)) : 0;
            }

            ClearAcopio();
            JsonValue acopio;
            if (state.TryGet("acopio", out acopio) && acopio.Type == JsonType.Object)
            {
                JsonObject a = acopio.AsObject();
                int kind = a.GetInt("kind", 0);
                if (kind == (int)RemedyKind.Expand || kind == (int)RemedyKind.Build || kind == (int)RemedyKind.Generator || kind == (int)RemedyKind.StorageWork)
                {
                    AcopioKind = (RemedyKind)kind;
                    AcopioTarget = a.GetString("target", null);
                    AcopioRecipe = a.GetString("recipe", null);
                    AcopioWork = a.GetString("work", null);
                    AcopioText = a.GetString("text", string.Empty);
                    AcopioSince = a.GetLong("since", Minute);
                    long deadline = a.GetLong("deadline", AcopioSince + AcopioMinutes);
                    AcopioCommission = a.GetBool("commission", false) && CommissionType != null && kind == (int)RemedyKind.Build;
                    // El grupo que precede a un encargo comparte el plazo del encargo: el tope es el mayor.
                    AcopioDeadline = Math.Max(AcopioSince + 1, Math.Min(AcopioSince + Math.Max(MaxAcopioMinutes, MaxCommissionAcopioMinutes), deadline));
                    foreach (JsonValue v in a.GetArray("paused", true).Items) _paused.Add(v.AsString());
                }
                else
                {
                    context.Warn("ACOPIO DE LA DIRECCIÓN DE PRODUCCIÓN NO RECONOCIDO: DESCARTADO");
                }
            }

            Array.Clear(_coverage, 0, _coverage.Length);
            Array.Clear(_coverageAt, 0, _coverageAt.Length);
            foreach (JsonValue v in state.GetArray("raised", true).Items)
            {
                JsonObject r = v.AsObject();
                int item = r.GetInt("item", -1);
                if (item < 0 || item > 4095) continue;
                EnsureItems(item + 1);
                _coverage[item] = Math.Min(MaxCoverageHours, Math.Max(0, r.GetDouble("hours", 0)));
                _coverageAt[item] = r.GetLong("at", Minute);
            }

            _lastOrders.Clear();
            foreach (JsonValue v in state.GetArray("lastOrders", true).Items)
            {
                JsonObject r = v.AsObject();
                string key = r.GetString("key", null);
                if (!string.IsNullOrEmpty(key)) _lastOrders[key] = r.GetLong("at", 0);
            }

            _journal.Clear();
            foreach (JsonValue v in state.GetArray("journal", true).Items)
            {
                JsonObject r = v.AsObject();
                if (_journal.Count >= JournalSize) _journal.RemoveAt(0);
                _journal.Add(new DirectorateEntry(r.GetLong("minute", 0), (DirectorateEntryKind)Math.Max(0, Math.Min((int)DirectorateEntryKind.Commission, r.GetInt("kind", 0))), r.GetString("text", string.Empty)));
            }

            Revision++;
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(_delegations[0]).Add(_delegations[1]).Add(_delegations[2]).Add(CoverageHours).Add(Minute)
                .Add(LastWorkMinute).Add(AcopioEndedMinute).Add(OrdersApplied).Add(WorksDone).Add(Acopios)
                .Add(AcopiosCompleted).Add(AcopiosAbandoned).Add(TargetsSet).Add(CoverageRaises)
                .Add((int)AcopioKind).Add(AcopioTarget ?? string.Empty).Add(AcopioRecipe ?? string.Empty).Add(AcopioWork ?? string.Empty)
                .Add(AcopioSince).Add(AcopioDeadline).Add(WorksDeferred).Add(PowerFirst).Add(AcopioCommission)
                .Add(CommissionType ?? string.Empty).Add(CommissionRecipe ?? string.Empty).Add(CommissionSince).Add(CommissionsBuilt).Add(_paused.Count);
            for (int i = 0; i < _paused.Count; i++) hasher.Add(_paused[i]);
            for (int i = 0; i < _coverage.Length; i++)
            {
                if (_coverage[i] > 0) hasher.Add(i).Add(_coverage[i]).Add(_coverageAt[i]);
            }

            hasher.Add(_lastOrders.Count);
            foreach (KeyValuePair<string, long> kv in _lastOrders) hasher.Add(kv.Key).Add(kv.Value);
            hasher.Add(_journal.Count);
        }
    }
}
