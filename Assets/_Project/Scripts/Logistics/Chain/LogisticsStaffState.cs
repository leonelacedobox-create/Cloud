using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Data;
using Retaguardia.Data.Items;

namespace Retaguardia.Logistics.Chain
{
    /// <summary>Competencias que el mando puede delegar en la Jefatura de Logística.</summary>
    public enum StaffDelegation : byte
    {
        /// <summary>Servicio permanente a cada puesto y ajuste de sus órdenes cuando el puesto se queda corto.</summary>
        Supply = 0,

        /// <summary>Políticas de escolta, puente aéreo a puestos aislados y salvamento de la carga perdida.</summary>
        Protection = 1,

        /// <summary>Política del taller y altas de vehículos cuando las órdenes se rechazan por falta de medios.</summary>
        Means = 2,
    }

    /// <summary>Clase de anotación del diario de la Jefatura.</summary>
    public enum StaffEntryKind : byte
    {
        Order = 0,
        Adjust = 1,
        Policy = 2,
        Vehicle = 3,
        Refused = 4,
        Delegation = 5,
        Veto = 6,
    }

    /// <summary>Política que la Jefatura puede cambiar (una vez cada 24 h como mucho).</summary>
    public enum StaffPolicy : byte
    {
        Escort = 0,
        Air = 1,
        Salvage = 2,
        Repair = 3,
    }

    /// <summary>Anotación del diario de la Jefatura de Logística.</summary>
    public sealed class StaffEntry
    {
        public StaffEntry(long minute, StaffEntryKind kind, string text)
        {
            Minute = minute;
            Kind = kind;
            Text = text ?? string.Empty;
        }

        /// <summary>Minuto de la Jefatura (desde su constitución).</summary>
        public long Minute { get; }

        public StaffEntryKind Kind { get; }

        public string Text { get; }
    }

    /// <summary>
    /// Jefatura de Logística (0.0.40, cierre de la fase 3). El mando le delega tres competencias y
    /// la Jefatura las ejerce cada 30 minutos sobre lo que mide la cadena de suministro:
    /// <list type="bullet">
    /// <item>SOSTENIMIENTO: alta de una orden permanente de palés (y de gasóleo si el puesto lo
    /// corre a cargo de Base Central) para cada puesto sin servicio; en sus propias órdenes, con el
    /// puesto corto de autonomía, sube el límite de riesgo (hasta 30 %), permite la salida de noche o
    /// sin escolta, admite un segundo convoy en marcha, sube el mínimo de disparo (hasta 60 %) y baja
    /// la reserva de gasóleo en origen de la cisterna parada por ella (hasta 100 L). No
    /// toca las órdenes del mando, nunca reactiva una orden que el mando suspendió ni repone la que
    /// dio de baja;</item>
    /// <item>PROTECCIÓN: escolta por riesgo con dos emboscadas en 24 h, puente aéreo a puestos
    /// aislados con menos de un día y salvamento de la carga perdida;</item>
    /// <item>MEDIOS: taller con reparación por debajo del 60 % y alta de un camión (o cisterna) cuando
    /// las órdenes se rechazan por falta de vehículos una hora seguida.</item>
    /// </list>
    /// Cada política, una vez cada 24 h como mucho; cada orden, un ajuste cada 2 h; un alta de
    /// vehículo cada 12 h. Se guarda la delegación, las órdenes propias, los vetos, los plazos, los
    /// contadores y el diario (<c>log.staff</c>).
    /// </summary>
    public sealed class LogisticsStaffState : ISaveParticipant, IStateHashContributor
    {
        public const string Unlock = "unl.logstaff";

        public const string Callsign = "JEFATURA DE LOGÍSTICA";

        public const int CycleMinutes = 30;

        public const int MaxDiary = 16;

        /// <summary>Minutos entre ajustes de una misma orden.</summary>
        public const int AdjustCooldown = 120;

        /// <summary>Minutos entre cambios de una misma política.</summary>
        public const int PolicyCooldown = 1440;

        /// <summary>Minutos entre altas de vehículo.</summary>
        public const int VehicleCooldown = 720;

        /// <summary>Límite de riesgo máximo que fija la Jefatura.</summary>
        public const double RiskCap = 0.3;

        /// <summary>Reserva de gasóleo en origen por debajo de la cual la Jefatura no baja una orden de cisterna.</summary>
        public const double ReserveFloor = 100;

        /// <summary>Mínimo de disparo máximo que fija la Jefatura.</summary>
        public const double ThresholdCap = 0.6;

        /// <summary>Emboscadas en 24 h para pedir escolta por riesgo.</summary>
        public const int AmbushAlarm = 2;

        /// <summary>Ciclos seguidos con órdenes rechazadas por falta de vehículos para dar un alta.</summary>
        public const int NoUnitsCycles = 2;

        /// <summary>Autonomía (días) desde la que la Jefatura devuelve una orden a un convoy en marcha.</summary>
        public const double RelaxDays = 3;

        private static readonly int Delegations = 3;
        private static readonly int Policies = 4;

        private readonly bool[] _delegated = new bool[Delegations];
        private readonly long[] _policyMinute = new long[Policies];
        private readonly List<StaffEntry> _diary = new List<StaffEntry>();
        private readonly List<int> _owned = new List<int>();
        private readonly List<string> _vetoed = new List<string>();
        private readonly List<string> _services = new List<string>();
        private readonly SortedDictionary<int, long> _adjusted = new SortedDictionary<int, long>();
        private readonly int[] _ambushes = new int[25];

        public LogisticsStaffState(GameCatalog catalog)
        {
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            ResetClocks();
        }

        public GameCatalog Catalog { get; }

        /// <summary>Diario, de la anotación más reciente a la más antigua.</summary>
        public IReadOnlyList<StaffEntry> Diary => _diary;

        /// <summary>Órdenes permanentes que dio de alta la Jefatura.</summary>
        public IReadOnlyList<int> Owned => _owned;

        /// <summary>Servicios ("destino|clase") que el mando dio de baja y la Jefatura no repone.</summary>
        public IReadOnlyList<string> Vetoed => _vetoed;

        /// <summary>Minutos desde la constitución de la Jefatura.</summary>
        public long Minute { get; internal set; }

        /// <summary>Muestras horarias de emboscadas tomadas.</summary>
        internal int AmbushSamples { get; set; }

        internal int[] AmbushRing => _ambushes;

        public long LastVehicle { get; internal set; }

        public int NoUnitsRun { get; internal set; }

        public int TotalOrders { get; internal set; }

        public int TotalAdjustments { get; internal set; }

        public int TotalPolicies { get; internal set; }

        public int TotalVehicles { get; internal set; }

        public int TotalRefused { get; internal set; }

        /// <summary>Última negativa anotada (para no repetirla).</summary>
        internal string LastRefusal { get; set; } = string.Empty;

        public int Revision { get; private set; }

        internal void Touch() => Revision++;

        public bool Delegated(StaffDelegation d) => (int)d < Delegations && _delegated[(int)d];

        public int DelegatedCount
        {
            get
            {
                int n = 0;
                foreach (bool b in _delegated) if (b) n++;
                return n;
            }
        }

        internal void SetDelegated(StaffDelegation d, bool on)
        {
            _delegated[(int)d] = on;
            Touch();
        }

        public long PolicyMinute(StaffPolicy p) => _policyMinute[(int)p];

        internal void SetPolicyMinute(StaffPolicy p, long minute) => _policyMinute[(int)p] = minute;

        public bool PolicyReady(StaffPolicy p) => Minute - _policyMinute[(int)p] >= PolicyCooldown;

        public bool Owns(int orderId) => _owned.Contains(orderId);

        internal void Own(int orderId)
        {
            if (!_owned.Contains(orderId)) _owned.Add(orderId);
            Touch();
        }

        internal void Disown(int orderId)
        {
            _owned.Remove(orderId);
            _adjusted.Remove(orderId);
            Touch();
        }

        public static string Key(string targetId, bool fuel) => targetId + (fuel ? "|F" : "|P");

        private readonly Dictionary<string, string> _palletKeys = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _fuelKeys = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>
        /// <see cref="Key"/> compuesta una vez por destino y clase (0.0.82): el ciclo de
        /// sostenimiento la pedía dos veces por orden permanente y una por puesto en cada pasada.
        /// </summary>
        internal string KeyOf(string targetId, bool fuel)
        {
            Dictionary<string, string> keys = fuel ? _fuelKeys : _palletKeys;
            string key;
            if (!keys.TryGetValue(targetId, out key))
            {
                key = Key(targetId, fuel);
                keys.Add(targetId, key);
            }

            return key;
        }

        public bool IsVetoed(string key) => _vetoed.Contains(key);

        /// <summary>Servicios permanentes ("destino|clase") vistos en el último ciclo de sostenimiento.</summary>
        internal List<string> Services => _services;

        internal void Veto(string key)
        {
            if (!_vetoed.Contains(key)) _vetoed.Add(key);
            Touch();
        }

        internal void ClearVetoes()
        {
            _vetoed.Clear();
            Touch();
        }

        public bool CanAdjust(int orderId)
        {
            long last;
            return !_adjusted.TryGetValue(orderId, out last) || Minute - last >= AdjustCooldown;
        }

        internal void Adjusted(int orderId) => _adjusted[orderId] = Minute;

        /// <summary>Emboscadas de las últimas 24 h (con la muestra horaria más antigua retenida).</summary>
        public int Ambushes24h(int totalNow)
        {
            if (AmbushSamples <= 0) return 0;
            int oldest = Math.Max(0, AmbushSamples - _ambushes.Length);
            return Math.Max(0, totalNow - _ambushes[oldest % _ambushes.Length]);
        }

        internal void SampleAmbushes(int total)
        {
            _ambushes[AmbushSamples % _ambushes.Length] = total;
            AmbushSamples++;
        }

        internal void Note(StaffEntryKind kind, string text)
        {
            _diary.Insert(0, new StaffEntry(Minute, kind, text));
            if (_diary.Count > MaxDiary) _diary.RemoveAt(_diary.Count - 1);
            Touch();
        }

        public static string Label(StaffDelegation d)
        {
            switch (d)
            {
                case StaffDelegation.Supply: return "SOSTENIMIENTO DE LOS PUESTOS";
                case StaffDelegation.Protection: return "PROTECCIÓN DE LA RED";
                default: return "MEDIOS DE TRANSPORTE";
            }
        }

        public static string Short(StaffDelegation d)
        {
            switch (d)
            {
                case StaffDelegation.Supply: return "SOSTENIMIENTO";
                case StaffDelegation.Protection: return "PROTECCIÓN";
                default: return "MEDIOS";
            }
        }

        public static string Scope(StaffDelegation d)
        {
            switch (d)
            {
                case StaffDelegation.Supply:
                    return "ORDEN PERMANENTE A CADA PUESTO SIN SERVICIO; EN SUS ÓRDENES, CON EL PUESTO CORTO DE AUTONOMÍA, MÁS RIESGO (HASTA 30 %), SALIDA DE NOCHE O SIN ESCOLTA, SEGUNDO CONVOY Y MÍNIMO MÁS ALTO (HASTA 60 %) Y MENOS RESERVA DE GASÓLEO EN ORIGEN (HASTA 100 L). LAS ÓRDENES DEL MANDO NO SE TOCAN";
                case StaffDelegation.Protection:
                    return "ESCOLTA POR RIESGO TRAS DOS EMBOSCADAS EN 24 H, PUENTE AÉREO A PUESTOS AISLADOS CON MENOS DE UN DÍA Y SALVAMENTO DE LA CARGA PERDIDA";
                default:
                    return "TALLER CON REPARACIÓN BAJO EL 60 % Y ALTA DE CAMIÓN O CISTERNA CUANDO LAS ÓRDENES SE RECHAZAN POR FALTA DE VEHÍCULOS";
            }
        }

        private void ResetClocks()
        {
            for (int i = 0; i < _policyMinute.Length; i++) _policyMinute[i] = -PolicyCooldown;
            LastVehicle = -VehicleCooldown;
        }

        public string SaveKey => "log.staff";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("minute", Minute);
            var delegated = new JsonArray();
            foreach (bool b in _delegated) delegated.Add(b);
            root.Set("delegated", delegated);
            var policies = new JsonArray();
            foreach (long m in _policyMinute) policies.Add(m);
            root.Set("policies", policies);
            root.Set("vehicle", LastVehicle);
            root.Set("noUnits", NoUnitsRun);
            root.Set("orders", TotalOrders);
            root.Set("adjust", TotalAdjustments);
            root.Set("policyChanges", TotalPolicies);
            root.Set("vehicles", TotalVehicles);
            root.Set("refused", TotalRefused);
            root.Set("lastRefusal", LastRefusal);
            root.Set("ambushSamples", AmbushSamples);
            var ring = new JsonArray();
            foreach (int a in _ambushes) ring.Add(a);
            root.Set("ambushes", ring);
            var owned = new JsonArray();
            foreach (int id in _owned) owned.Add(id);
            root.Set("owned", owned);
            var vetoed = new JsonArray();
            foreach (string v in _vetoed) vetoed.Add(v);
            root.Set("vetoed", vetoed);
            var services = new JsonArray();
            foreach (string v in _services) services.Add(v);
            root.Set("services", services);
            var adjusted = new JsonArray();
            foreach (KeyValuePair<int, long> kv in _adjusted) adjusted.Add(new JsonObject().Set("id", kv.Key).Set("at", kv.Value));
            root.Set("adjusted", adjusted);
            var diary = new JsonArray();
            foreach (StaffEntry e in _diary) diary.Add(new JsonObject().Set("m", e.Minute).Set("k", (int)e.Kind).Set("t", e.Text));
            root.Set("diary", diary);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            Minute = Math.Max(0, state.GetLong("minute", 0));
            Array.Clear(_delegated, 0, _delegated.Length);
            JsonArray delegated = state.GetArray("delegated", true);
            for (int i = 0; i < _delegated.Length && i < delegated.Count; i++) _delegated[i] = delegated[i].AsBool();
            ResetClocks();
            JsonArray policies = state.GetArray("policies", true);
            for (int i = 0; i < _policyMinute.Length && i < policies.Count; i++) _policyMinute[i] = policies[i].AsLong();
            LastVehicle = state.GetLong("vehicle", -VehicleCooldown);
            NoUnitsRun = Math.Max(0, state.GetInt("noUnits", 0));
            TotalOrders = Math.Max(0, state.GetInt("orders", 0));
            TotalAdjustments = Math.Max(0, state.GetInt("adjust", 0));
            TotalPolicies = Math.Max(0, state.GetInt("policyChanges", 0));
            TotalVehicles = Math.Max(0, state.GetInt("vehicles", 0));
            TotalRefused = Math.Max(0, state.GetInt("refused", 0));
            LastRefusal = state.GetString("lastRefusal", string.Empty);
            AmbushSamples = Math.Max(0, state.GetInt("ambushSamples", 0));
            Array.Clear(_ambushes, 0, _ambushes.Length);
            JsonArray ring = state.GetArray("ambushes", true);
            for (int i = 0; i < _ambushes.Length && i < ring.Count; i++) _ambushes[i] = Math.Max(0, ring[i].AsInt());
            _owned.Clear();
            JsonArray owned = state.GetArray("owned", true);
            for (int i = 0; i < owned.Count; i++)
            {
                int id = owned[i].AsInt();
                if (id > 0 && !_owned.Contains(id)) _owned.Add(id);
            }

            _vetoed.Clear();
            JsonArray vetoed = state.GetArray("vetoed", true);
            for (int i = 0; i < vetoed.Count; i++)
            {
                string v = vetoed[i].AsString();
                if (!string.IsNullOrEmpty(v) && !_vetoed.Contains(v)) _vetoed.Add(v);
            }

            _services.Clear();
            JsonArray services = state.GetArray("services", true);
            for (int i = 0; i < services.Count; i++)
            {
                string v = services[i].AsString();
                if (!string.IsNullOrEmpty(v) && !_services.Contains(v)) _services.Add(v);
            }

            _adjusted.Clear();
            JsonArray adjusted = state.GetArray("adjusted", true);
            for (int i = 0; i < adjusted.Count; i++)
            {
                JsonObject o = adjusted[i].AsObject();
                int id = o.GetInt("id", 0);
                if (id > 0) _adjusted[id] = o.GetLong("at", 0);
            }

            _diary.Clear();
            JsonArray diary = state.GetArray("diary", true);
            for (int i = 0; i < diary.Count && _diary.Count < MaxDiary; i++)
            {
                JsonObject o = diary[i].AsObject();
                int k = o.GetInt("k", 0);
                _diary.Add(new StaffEntry(Math.Max(0, o.GetLong("m", 0)), k >= 0 && k <= (int)StaffEntryKind.Veto ? (StaffEntryKind)k : StaffEntryKind.Order, o.GetString("t", string.Empty)));
            }

            Touch();
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Minute).Add(LastVehicle).Add(NoUnitsRun).Add(TotalOrders).Add(TotalAdjustments).Add(TotalPolicies).Add(TotalVehicles).Add(TotalRefused)
                .Add(LastRefusal).Add(AmbushSamples);
            foreach (bool b in _delegated) hasher.Add(b);
            foreach (long m in _policyMinute) hasher.Add(m);
            foreach (int a in _ambushes) hasher.Add(a);
            hasher.Add(_owned.Count);
            foreach (int id in _owned) hasher.Add(id);
            hasher.Add(_vetoed.Count);
            foreach (string v in _vetoed) hasher.Add(v);
            hasher.Add(_services.Count);
            foreach (string v in _services) hasher.Add(v);
            hasher.Add(_adjusted.Count);
            foreach (KeyValuePair<int, long> kv in _adjusted) hasher.Add(kv.Key).Add(kv.Value);
            hasher.Add(_diary.Count);
            foreach (StaffEntry e in _diary) hasher.Add(e.Minute).Add((int)e.Kind).Add(e.Text);
        }
    }
}
