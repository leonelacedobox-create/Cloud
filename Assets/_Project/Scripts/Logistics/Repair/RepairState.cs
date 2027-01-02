using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Items;
using Retaguardia.Logistics.Fleet;

namespace Retaguardia.Logistics.Repair
{
    /// <summary>Umbral de chasis con el que el taller llama a reparación a las unidades del parque.</summary>
    public enum RepairPolicy
    {
        /// <summary>Solo por orden del mando.</summary>
        Off = 0,

        Below40 = 1,

        Below60 = 2,

        Below80 = 3,
    }

    /// <summary>
    /// Trabajo de taller de una unidad del parque (0.0.35): reparación de chasis proporcional al daño,
    /// revisión periódica o ambas. El material se consume al pasar al foso; el chasis se recupera
    /// minuto a minuto y la revisión se anota al terminar.
    /// </summary>
    public sealed class RepairJob
    {
        internal RepairJob(int ticket, int serial, string callsign)
        {
            Ticket = ticket;
            Serial = serial;
            Callsign = callsign;
        }

        /// <summary>Orden de entrada en el taller (no se reutiliza).</summary>
        public int Ticket { get; }

        public int Serial { get; }

        public string Callsign { get; }

        /// <summary>Incluye reparación de chasis.</summary>
        public bool Repair { get; internal set; }

        /// <summary>Incluye revisión periódica.</summary>
        public bool Service { get; internal set; }

        /// <summary>Entró por la política automática.</summary>
        public bool Auto { get; internal set; }

        /// <summary>Chasis al entrar.</summary>
        public double FromCondition { get; internal set; }

        /// <summary>Minutos de foso de la reparación a ritmo nominal.</summary>
        public double RepairMinutes { get; internal set; }

        /// <summary>Minutos de foso de la revisión a ritmo nominal.</summary>
        public double ServiceMinutes { get; internal set; }

        /// <summary>Minutos de trabajo realizados (a ritmo nominal).</summary>
        public double Elapsed { get; internal set; }

        /// <summary>En el foso: material consumido.</summary>
        public bool Started { get; internal set; }

        /// <summary>Material del trabajo, fijado al entrar.</summary>
        public ItemBundle Cost { get; internal set; } = ItemBundle.Empty;

        /// <summary>Minuto de taller de la entrada.</summary>
        public long Entered { get; internal set; }

        /// <summary>Minuto de taller del paso al foso (−1 en cola).</summary>
        public long StartedAt { get; internal set; } = -1;

        /// <summary>Motivo de la espera en cola (vacío en el foso).</summary>
        public string Hold { get; internal set; } = string.Empty;

        /// <summary>La falta de material ya se notificó.</summary>
        internal bool ShortReported { get; set; }

        /// <summary>
        /// 0.0.90: firma de lo que dice <see cref="Hold"/> (puesto en la cola o lo que falta de cada material), para no
        /// recomponer el texto cada minuto. No se guarda: tras cargar vale <see cref="long.MinValue"/> y se recompone.
        /// </summary>
        internal long HoldKey { get; set; } = long.MinValue;

        public double TotalMinutes => RepairMinutes + ServiceMinutes;

        public double Remaining => Math.Max(0, TotalMinutes - Elapsed);

        public double Progress => TotalMinutes <= 1e-9 ? 1 : Math.Max(0, Math.Min(1, Elapsed / TotalMinutes));

        /// <summary>Chasis que corresponde al trabajo realizado.</summary>
        public double ConditionAt(double elapsed)
        {
            if (!Repair || RepairMinutes <= 1e-9) return FromCondition;
            return FromCondition + (1 - FromCondition) * Math.Max(0, Math.Min(1, elapsed / RepairMinutes));
        }
    }

    /// <summary>
    /// TALLER DEL PARQUE MÓVIL (0.0.35): trabajos en cola por prioridad, fosos y ritmo de trabajo
    /// (mejoras), política automática de reparación y revisiones, material consumido y totales.
    /// </summary>
    public sealed class RepairState : ISaveParticipant, IStateHashContributor, IRestoreFinalizer
    {
        public const string Callsign = "TALLER DEL PARQUE";

        /// <summary>Trabajos en el taller como máximo (en foso y en cola).</summary>
        public const int MaxJobs = 12;

        /// <summary>Fosos sin mejoras.</summary>
        public const double BaseBays = 1;

        public const int MaxBays = 4;

        /// <summary>Daño mínimo que justifica una reparación (por orden del mando).</summary>
        public const double MinRepair = 0.01;

        /// <summary>Daño mínimo que repara la política automática al entrar una unidad por revisión.</summary>
        public const double AutoRepairMinimum = 0.05;

        /// <summary>Minutos mínimos de foso de un trabajo.</summary>
        public const double MinMinutes = 10;

        /// <summary>Cadencia de la política automática.</summary>
        public const int AutoEvaluateMinutes = 5;

        /// <summary>Intervalo del parte del taller.</summary>
        public const int ReportMinutes = 720;

        private readonly List<RepairJob> _jobs = new List<RepairJob>();
        private readonly double[] _spent;

        public RepairState(GameCatalog catalog)
        {
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _spent = new double[catalog.Items.Count];
        }

        public GameCatalog Catalog { get; }

        /// <summary>Trabajos por prioridad: primero los del foso, después la cola.</summary>
        public IReadOnlyList<RepairJob> Jobs => _jobs;

        public long Minute { get; internal set; }

        public int NextTicket { get; internal set; } = 1;

        /// <summary>Fosos disponibles (estadística <c>fleet.repair.bays</c>).</summary>
        public int Bays { get; internal set; } = (int)BaseBays;

        /// <summary>Ritmo de trabajo (estadística <c>fleet.repair.speed</c>): minutos de trabajo por minuto.</summary>
        public double Speed { get; internal set; } = 1;

        public RepairPolicy Policy { get; internal set; }

        /// <summary>La política automática lleva también las revisiones vencidas.</summary>
        public bool Services { get; internal set; }

        public int TotalJobs { get; internal set; }

        public int TotalRepairs { get; internal set; }

        public int TotalServices { get; internal set; }

        /// <summary>Revisiones aplazadas por falta de material (el foso hizo solo el chasis, 0.0.40).</summary>
        public int DeferredServices { get; internal set; }

        public int AutoJobs { get; internal set; }

        public int TotalWithdrawn { get; internal set; }

        /// <summary>Chasis recuperado en total (suma de fracciones).</summary>
        public double TotalRestored { get; internal set; }

        /// <summary>Minutos de foso trabajados (a ritmo nominal).</summary>
        public double TotalMinutes { get; internal set; }

        public int PeriodRepairs { get; internal set; }

        public int PeriodServices { get; internal set; }

        public double PeriodRestored { get; internal set; }

        /// <summary>Contador de cambios de estructura para la presentación.</summary>
        public int Revision { get; private set; }

        /// <summary>Trabajos en el foso.</summary>
        public int Working
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _jobs.Count; i++)
                {
                    if (_jobs[i].Started) n++;
                }

                return n;
            }
        }

        /// <summary>Trabajos en cola.</summary>
        public int Waiting => _jobs.Count - Working;

        /// <summary>Material consumido en total por el taller.</summary>
        public double Spent(ItemId item) => item.Index >= 0 && item.Index < _spent.Length ? _spent[item.Index] : 0;

        public static double Threshold(RepairPolicy policy)
        {
            switch (policy)
            {
                case RepairPolicy.Below40: return 0.4;
                case RepairPolicy.Below60: return 0.6;
                case RepairPolicy.Below80: return 0.8;
                default: return 0;
            }
        }

        public RepairJob Of(int serial)
        {
            for (int i = 0; i < _jobs.Count; i++)
            {
                if (_jobs[i].Serial == serial) return _jobs[i];
            }

            return null;
        }

        /// <summary>Puesto en cola (1 = el siguiente en pasar al foso; 0 si está en el foso o no está).</summary>
        public int QueuePosition(RepairJob job)
        {
            int n = 0;
            for (int i = 0; i < _jobs.Count; i++)
            {
                if (_jobs[i].Started) continue;
                n++;
                if (_jobs[i] == job) return n;
            }

            return 0;
        }

        internal void Touch() => Revision++;

        // Búfer del parte de entrada en el taller (0.0.96).
        private TextComposer _draft;

        /// <summary>El búfer vacío en que <see cref="RepairOps"/> compone el parte de entrada en el taller (0.0.96).</summary>
        internal TextComposer Draft() => (_draft ??= new TextComposer(256)).Begin();

        internal RepairJob Open(FleetUnit unit)
        {
            var job = new RepairJob(NextTicket++, unit.Serial, unit.Callsign) { Entered = Minute };
            _jobs.Add(job);
            Touch();
            return job;
        }

        internal void Close(RepairJob job)
        {
            _jobs.Remove(job);
            Touch();
        }

        /// <summary>Adelanta el trabajo al primer puesto de la cola. Falso si ya estaba o está en el foso.</summary>
        internal bool Promote(RepairJob job)
        {
            int index = _jobs.IndexOf(job);
            if (index < 0 || job.Started) return false;
            int first = 0;
            while (first < _jobs.Count && _jobs[first].Started) first++;
            if (index == first) return false;
            _jobs.RemoveAt(index);
            _jobs.Insert(first, job);
            Touch();
            return true;
        }

        /// <summary>Pasa el trabajo al foso detrás de los que ya trabajan.</summary>
        internal void Start(RepairJob job)
        {
            int index = _jobs.IndexOf(job);
            if (index < 0) return;
            int working = 0;
            for (int i = 0; i < _jobs.Count; i++)
            {
                if (_jobs[i].Started && _jobs[i] != job) working++;
            }

            _jobs.RemoveAt(index);
            _jobs.Insert(Math.Min(working, _jobs.Count), job);
            job.Started = true;
            job.StartedAt = Minute;
            job.Hold = string.Empty;
            job.HoldKey = long.MinValue;
            for (int i = 0; i < job.Cost.Count; i++)
            {
                int k = job.Cost[i].Item.Index;
                if (k >= 0 && k < _spent.Length) _spent[k] += job.Cost[i].Amount;
            }

            Touch();
        }

        public string SaveKey => "log.repair";

        public JsonObject CaptureState()
        {
            ItemCatalog items = Catalog.Items;
            var root = new JsonObject();
            root.Set("minute", Minute);
            root.Set("next", NextTicket);
            root.Set("bays", Bays);
            root.Set("speed", Speed);
            root.Set("policy", (int)Policy);
            root.Set("services", Services);
            root.Set("jobs", TotalJobs);
            root.Set("repairs", TotalRepairs);
            root.Set("serviced", TotalServices);
            root.Set("deferred", DeferredServices);
            root.Set("auto", AutoJobs);
            root.Set("withdrawn", TotalWithdrawn);
            root.Set("restored", TotalRestored);
            root.Set("worked", TotalMinutes);
            root.Set("periodRepairs", PeriodRepairs);
            root.Set("periodServices", PeriodServices);
            root.Set("periodRestored", PeriodRestored);
            var spent = new JsonObject();
            for (int i = 0; i < _spent.Length; i++)
            {
                if (_spent[i] > 0) spent.Set(items[new ItemId(i)].Id, _spent[i]);
            }

            root.Set("spent", spent);
            var jobs = new JsonArray();
            for (int i = 0; i < _jobs.Count; i++)
            {
                RepairJob j = _jobs[i];
                var o = new JsonObject();
                o.Set("ticket", j.Ticket);
                o.Set("serial", j.Serial);
                o.Set("callsign", j.Callsign);
                o.Set("repair", j.Repair);
                o.Set("service", j.Service);
                o.Set("auto", j.Auto);
                o.Set("from", j.FromCondition);
                o.Set("repairMin", j.RepairMinutes);
                o.Set("serviceMin", j.ServiceMinutes);
                o.Set("elapsed", j.Elapsed);
                o.Set("started", j.Started);
                o.Set("entered", j.Entered);
                o.Set("startedAt", j.StartedAt);
                o.Set("hold", j.Hold);
                o.Set("short", j.ShortReported);
                var cost = new JsonArray();
                for (int k = 0; k < j.Cost.Count; k++) cost.Add(new JsonObject().Set("item", items[j.Cost[k].Item].Id).Set("amount", j.Cost[k].Amount));
                o.Set("cost", cost);
                jobs.Add(o);
            }

            root.Set("list", jobs);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            _jobs.Clear();
            Array.Clear(_spent, 0, _spent.Length);
            Minute = Math.Max(0, state.GetLong("minute", 0));
            NextTicket = Math.Max(1, state.GetInt("next", 1));
            Bays = Math.Max(1, Math.Min(MaxBays, state.GetInt("bays", (int)BaseBays)));
            Speed = Math.Max(0.1, Math.Min(10, Finite(state.GetDouble("speed", 1), 1)));
            int policy = state.GetInt("policy", 0);
            Policy = policy >= (int)RepairPolicy.Off && policy <= (int)RepairPolicy.Below80 ? (RepairPolicy)policy : RepairPolicy.Off;
            Services = state.GetBool("services", false);
            TotalJobs = Math.Max(0, state.GetInt("jobs", 0));
            TotalRepairs = Math.Max(0, state.GetInt("repairs", 0));
            TotalServices = Math.Max(0, state.GetInt("serviced", 0));
            DeferredServices = Math.Max(0, state.GetInt("deferred", 0));
            AutoJobs = Math.Max(0, state.GetInt("auto", 0));
            TotalWithdrawn = Math.Max(0, state.GetInt("withdrawn", 0));
            TotalRestored = Positive(state.GetDouble("restored", 0));
            TotalMinutes = Positive(state.GetDouble("worked", 0));
            PeriodRepairs = Math.Max(0, state.GetInt("periodRepairs", 0));
            PeriodServices = Math.Max(0, state.GetInt("periodServices", 0));
            PeriodRestored = Positive(state.GetDouble("periodRestored", 0));
            JsonValue spentValue;
            if (state.TryGet("spent", out spentValue) && spentValue is JsonObject spent)
            {
                foreach (string key in spent.Keys)
                {
                    ItemId item;
                    if (Catalog.Items.TryGet(key, out item)) _spent[item.Index] = Positive(spent.GetDouble(key, 0));
                }
            }

            JsonArray list = state.GetArray("list", true);
            var seen = new HashSet<int>();
            for (int i = 0; i < list.Count; i++)
            {
                JsonObject o = list[i].AsObject();
                int serial = o.GetInt("serial", 0);
                if (serial <= 0 || !seen.Add(serial))
                {
                    context.Warn("TRABAJO DE TALLER DUPLICADO O SIN VEHÍCULO DESCARTADO");
                    continue;
                }

                var job = new RepairJob(Math.Max(1, o.GetInt("ticket", 1)), serial, o.GetString("callsign", "VEHÍCULO"))
                {
                    Repair = o.GetBool("repair", false),
                    Service = o.GetBool("service", false),
                    Auto = o.GetBool("auto", false),
                    FromCondition = Math.Max(0, Math.Min(1, Finite(o.GetDouble("from", 1), 1))),
                    RepairMinutes = Positive(o.GetDouble("repairMin", 0)),
                    ServiceMinutes = Positive(o.GetDouble("serviceMin", 0)),
                    Elapsed = Positive(o.GetDouble("elapsed", 0)),
                    Started = o.GetBool("started", false),
                    Entered = Math.Max(0, Math.Min(Minute, o.GetLong("entered", 0))),
                    StartedAt = Math.Min(Minute, o.GetLong("startedAt", -1)),
                    Hold = o.GetString("hold", string.Empty),
                    ShortReported = o.GetBool("short", false),
                };
                if (!job.Repair && !job.Service) job.Service = true;
                job.Elapsed = Math.Min(job.Elapsed, job.TotalMinutes);
                if (!job.Started) job.StartedAt = -1;
                var cost = new List<ItemAmount>();
                JsonArray costArray = o.GetArray("cost", true);
                for (int k = 0; k < costArray.Count; k++)
                {
                    JsonObject c = costArray[k].AsObject();
                    ItemId item;
                    string key = c.GetString("item", string.Empty);
                    if (!Catalog.Items.TryGet(key, out item))
                    {
                        context.Warn("MATERIAL DE TALLER RETIRADO DEL CATÁLOGO DESCARTADO: " + key);
                        continue;
                    }

                    double amount = Positive(c.GetDouble("amount", 0));
                    if (amount > 0) cost.Add(new ItemAmount(item, amount));
                }

                job.Cost = cost.Count == 0 ? ItemBundle.Empty : new ItemBundle(cost);
                NextTicket = Math.Max(NextTicket, job.Ticket + 1);
                _jobs.Add(job);
            }

            // Los trabajos en el foso van primero.
            _jobs.Sort((a, b) => a.Started == b.Started ? 0 : a.Started ? -1 : 1);
            Touch();
        }

        public void OnRestoreCompleted(RestoreContext context)
        {
            FleetState fleet;
            if (!context.Simulation.Services.TryGet(out fleet)) return;
            for (int i = _jobs.Count - 1; i >= 0; i--)
            {
                RepairJob j = _jobs[i];
                FleetUnit unit = fleet.Unit(j.Serial);
                if (unit != null && unit.Status == FleetUnitStatus.Workshop) continue;
                context.Warn("TRABAJO DE TALLER DE " + j.Callsign + " SIN EL VEHÍCULO EN EL TALLER: ANULADO");
                _jobs.RemoveAt(i);
            }

            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit unit = fleet.Units[i];
                if (unit.Status != FleetUnitStatus.Workshop || Of(unit.Serial) != null) continue;
                context.Warn(unit.Callsign + " EN EL TALLER SIN TRABAJO ABIERTO: VUELVE AL PARQUE");
                fleet.LeaveWorkshop(unit);
            }

            Touch();
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Minute).Add(NextTicket).Add(Bays).Add(Speed).Add((int)Policy).Add(Services).Add(TotalJobs).Add(TotalRepairs).Add(TotalServices).Add(DeferredServices)
                .Add(AutoJobs).Add(TotalWithdrawn).Add(TotalRestored).Add(TotalMinutes).Add(PeriodRepairs).Add(PeriodServices).Add(PeriodRestored);
            for (int i = 0; i < _spent.Length; i++) hasher.Add(_spent[i]);
            hasher.Add(_jobs.Count);
            for (int i = 0; i < _jobs.Count; i++)
            {
                RepairJob j = _jobs[i];
                hasher.Add(j.Ticket).Add(j.Serial).Add(j.Repair).Add(j.Service).Add(j.Auto).Add(j.FromCondition).Add(j.RepairMinutes).Add(j.ServiceMinutes)
                    .Add(j.Elapsed).Add(j.Started).Add(j.Entered).Add(j.StartedAt).Add(j.Hold).Add(j.ShortReported).Add(j.Cost.Count);
                for (int k = 0; k < j.Cost.Count; k++) hasher.Add(j.Cost[k].Item.Index).Add(j.Cost[k].Amount);
            }
        }

        private static double Finite(double value, double fallback) => double.IsNaN(value) || double.IsInfinity(value) ? fallback : value;

        private static double Positive(double value) => double.IsNaN(value) || double.IsInfinity(value) || value < 0 ? 0 : value;
    }
}
