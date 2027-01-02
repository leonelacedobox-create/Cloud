using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Logistics.Orders
{
    /// <summary>Lo que dispara una orden permanente de ruta.</summary>
    public enum RouteOrderTrigger
    {
        /// <summary>Existencias del destino (con lo que va en camino) por debajo del mínimo.</summary>
        Threshold = 0,

        /// <summary>Servicio a intervalo fijo.</summary>
        Interval = 1,

        /// <summary>
        /// Tiempo restante de combate del sector del puesto (0.0.48, con lo que va en camino) por debajo
        /// de las horas de la orden. Solo palés a un puesto avanzado; sin seguimiento del tiempo de
        /// combate dispara por existencias.
        /// </summary>
        Endurance = 2,
    }

    /// <summary>Situación de una orden permanente en la última evaluación.</summary>
    public enum RouteOrderHold
    {
        /// <summary>Cumplida: despachó convoy en la última evaluación vencida.</summary>
        None = 0,

        /// <summary>Suspendida por el mando.</summary>
        Suspended = 1,

        /// <summary>Sin vencer: existencias sobre el mínimo o intervalo sin cumplir.</summary>
        NotDue = 2,

        /// <summary>Vencida con su tope de convoyes en marcha.</summary>
        InFlight = 3,

        /// <summary>Vencida dentro del plazo mínimo entre despachos.</summary>
        Cooldown = 4,

        /// <summary>Origen o destino en un depósito avanzado que no está operativo.</summary>
        Closed = 5,

        /// <summary>Solo de día y es de noche.</summary>
        Night = 6,

        /// <summary>Riesgo de contacto de ida y vuelta sobre el límite.</summary>
        Risk = 7,

        /// <summary>Exige escolta y no hay ninguna lista en el origen.</summary>
        NoEscort = 8,

        /// <summary>El despacho se rechazó (sin vehículos, sin carga…).</summary>
        Refused = 9,
    }

    /// <summary>Parámetro ajustable de una orden permanente.</summary>
    public enum RouteOrderSetting
    {
        Active = 0,
        Trigger = 1,
        Threshold = 2,
        Interval = 3,
        MaxRisk = 4,
        DaylightOnly = 5,
        RequireEscort = 6,
        MaxInFlight = 7,
        Reserve = 8,
        Priority = 9,

        /// <summary>Horas de tiempo restante de combate bajo las que dispara (0.0.48).</summary>
        CombatHours = 10,
    }

    /// <summary>Orden permanente de ruta: despacho automático entre dos nudos con sus condiciones.</summary>
    public sealed class StandingRouteOrder
    {
        private readonly List<int> _convoys = new List<int>();

        internal StandingRouteOrder(int id, RouteNodeDefinition origin, RouteNodeDefinition target, ConvoyKind kind)
        {
            Id = id;
            Origin = origin;
            Target = target;
            Kind = kind;
        }

        public int Id { get; }

        /// <summary>Base Central o un depósito avanzado.</summary>
        public RouteNodeDefinition Origin { get; }

        /// <summary>Puesto avanzado o depósito avanzado.</summary>
        public RouteNodeDefinition Target { get; }

        public ConvoyKind Kind { get; }

        public bool Active { get; internal set; } = true;

        public RouteOrderTrigger Trigger { get; internal set; } = RouteOrderTrigger.Threshold;

        /// <summary>Mínimo de existencias del destino (fracción de su capacidad).</summary>
        public double Threshold { get; internal set; } = RouteOrderState.DefaultThreshold;

        /// <summary>Horas entre servicios (disparo por intervalo).</summary>
        public int IntervalHours { get; internal set; } = RouteOrderState.DefaultInterval;

        /// <summary>Horas de tiempo restante de combate del sector bajo las que dispara (0.0.48).</summary>
        public double CombatHours { get; internal set; } = RouteOrderState.DefaultCombatHours;

        /// <summary>Tiempo restante de combate del sector en la última evaluación (NaN sin seguimiento; infinito sin consumo).</summary>
        public double Endurance { get; internal set; } = double.NaN;

        /// <summary>La orden puede disparar por tiempo de combate: palés a un puesto avanzado.</summary>
        public bool CombatCapable => Kind == ConvoyKind.Pallets && Target.Kind == RouteNodeKind.Outpost && Target.Sector != null;

        /// <summary>Riesgo de contacto de ida y vuelta máximo (0: sin límite).</summary>
        public double MaxRisk { get; internal set; }

        public bool DaylightOnly { get; internal set; }

        public bool RequireEscort { get; internal set; }

        /// <summary>Convoyes de esta orden a la vez camino del destino.</summary>
        public int MaxInFlight { get; internal set; } = 1;

        /// <summary>Litros que el despacho de combustible deja en el origen (además de la reserva de la guarnición).</summary>
        public double ReserveLiters { get; internal set; }

        /// <summary>Minuto en que vence el próximo servicio por intervalo.</summary>
        public long NextDue { get; internal set; }

        public long LastDispatch { get; internal set; } = -1;

        public long LastAttempt { get; internal set; } = -1;

        /// <summary>Minuto desde el que la orden está vencida sin cumplirse (-1 si no lo está).</summary>
        public long DueSince { get; internal set; } = -1;

        /// <summary>Ya se avisó con prioridad de que la orden lleva vencida sin cumplirse.</summary>
        public bool Escalated { get; internal set; }

        public int Dispatched { get; internal set; }

        /// <summary>Despachos rechazados.</summary>
        public int Refusals { get; internal set; }

        public RouteOrderHold Hold { get; internal set; } = RouteOrderHold.NotDue;

        /// <summary>Motivo detallado de la espera ("SIN VEHÍCULOS DE CARGA LISTOS", "RIESGO 31 % SOBRE 25 %").</summary>
        public string HoldDetail { get; internal set; } = string.Empty;

        /// <summary>Existencias del destino en la última evaluación (fracción, con lo que va en camino).</summary>
        public double Fill { get; internal set; } = 1;

        /// <summary>Riesgo de ida y vuelta en la última evaluación con plan.</summary>
        public double Risk { get; internal set; }

        /// <summary>Número del último convoy despachado (0 ninguno).</summary>
        public int LastConvoy { get; internal set; }

        /// <summary>Convoyes despachados por la orden que aún no han descargado.</summary>
        public IReadOnlyList<int> Convoys => _convoys;

        internal List<int> ConvoyList => _convoys;

        /// <summary>"PALÉS" / "GASÓLEO".</summary>
        public string KindText => Kind == ConvoyKind.Fuel ? "GASÓLEO" : "PALÉS";

        /// <summary>"ORDEN 3 (BC › PN · PALÉS)".</summary>
        public string Label => "ORDEN " + Id + " (" + Origin.Callsign + " › " + Target.Callsign + " · " + KindText + ")";

        /// <summary>El mismo texto que <see cref="Label"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public TextComposer AddLabel(TextComposer into)
            => into.Add("ORDEN ").Add(Id).Add(" (").Add(Origin.Callsign).Add(" › ").Add(Target.Callsign).Add(" · ").Add(KindText).Add(')');

        internal RoutePlan Plan { get; set; }

        internal int PlanRevision { get; set; } = -1;

        internal RouteCriterion PlanCriterion { get; set; }
    }

    /// <summary>
    /// Órdenes permanentes de ruta (0.0.33): hasta 12 órdenes de despacho automático por prioridad,
    /// cada una con origen (Base Central o depósito avanzado), destino (puesto o depósito), carga
    /// (palés según necesidad o gasóleo), disparo (existencias bajo mínimo o intervalo) y
    /// condiciones (riesgo máximo, solo de día, escolta obligatoria, convoyes en marcha, reserva).
    /// </summary>
    public sealed class RouteOrderState : ISaveParticipant, IStateHashContributor
    {
        public const string Unlock = "unl.orders";

        public const string Callsign = "MOVIMIENTOS";

        public const int MaxOrders = 12;

        public const double DefaultThreshold = 0.4;

        public const double MinThreshold = 0.1;

        public const double MaxThreshold = 0.9;

        public const double ThresholdStep = 0.1;

        public const int DefaultInterval = 6;

        /// <summary>Disparo por tiempo de combate (0.0.48): horas por defecto, mínimas, máximas y paso.</summary>
        public const double DefaultCombatHours = 24;

        public const double MinCombatHours = 6;

        public const double MaxCombatHours = 72;

        public const double CombatHoursStep = 6;

        /// <summary>Intervalos admitidos, en horas.</summary>
        public static readonly int[] Intervals = { 1, 2, 3, 4, 6, 8, 12, 24, 48 };

        public const double RiskStep = 0.05;

        public const double MaxRiskLimit = 0.5;

        public const int MaxInFlightLimit = 3;

        public const double ReserveStep = 50;

        public const double MaxReserve = 2000;

        /// <summary>
        /// Reserva por defecto de las órdenes de gasóleo desde Base Central: la mitad del depósito
        /// inicial de 400 L, para grupos electrógenos y parque móvil (0.0.40; antes 1000 L).
        /// </summary>
        public const double DefaultBaseReserve = 200;

        /// <summary>Minutos mínimos entre dos despachos de la misma orden.</summary>
        public const int CooldownMinutes = 20;

        /// <summary>Minutos de espera tras un despacho rechazado.</summary>
        public const int RetryMinutes = 10;

        /// <summary>Horas vencida sin cumplirse antes del aviso PRIORITARIO.</summary>
        public const int EscalateHours = 6;

        /// <summary>Días de consumo de repuestos que completa cada convoy de palés de una orden a un puesto.</summary>
        public const double PartsDays = 7;

        private readonly List<StandingRouteOrder> _orders = new List<StandingRouteOrder>();

        public RouteOrderState(GameCatalog catalog)
        {
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        }

        public GameCatalog Catalog { get; }

        /// <summary>Órdenes por prioridad (la primera se evalúa antes).</summary>
        public IReadOnlyList<StandingRouteOrder> Orders => _orders;

        internal List<StandingRouteOrder> OrderList => _orders;

        public int NextId { get; internal set; } = 1;

        /// <summary>Minutos de evaluación corridos.</summary>
        public long Minute { get; internal set; }

        public int TotalDispatched { get; internal set; }

        public int TotalRefused { get; internal set; }

        /// <summary>Cambia con el alta, la baja o el ajuste de órdenes (paneles).</summary>
        public int Revision { get; private set; }

        internal void Touch() => Revision++;

        public StandingRouteOrder Find(int id)
        {
            for (int i = 0; i < _orders.Count; i++)
            {
                if (_orders[i].Id == id) return _orders[i];
            }

            return null;
        }

        /// <summary>Orden con el mismo origen, destino y carga (null si ninguna).</summary>
        public StandingRouteOrder Same(RouteNodeDefinition origin, RouteNodeDefinition target, ConvoyKind kind)
        {
            for (int i = 0; i < _orders.Count; i++)
            {
                StandingRouteOrder o = _orders[i];
                if (o.Origin == origin && o.Target == target && o.Kind == kind) return o;
            }

            return null;
        }

        /// <summary>Órdenes activas.</summary>
        public int ActiveCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _orders.Count; i++)
                {
                    if (_orders[i].Active) n++;
                }

                return n;
            }
        }

        /// <summary>Órdenes vencidas sin cumplir por un motivo que pide atención (noche, riesgo, escolta, cierre, rechazo).</summary>
        public int Blocked
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _orders.Count; i++)
                {
                    if (IsBlocking(_orders[i].Hold)) n++;
                }

                return n;
            }
        }

        /// <summary>Motivo de espera que el mando debe atender.</summary>
        public static bool IsBlocking(RouteOrderHold hold)
            => hold == RouteOrderHold.Closed || hold == RouteOrderHold.Night || hold == RouteOrderHold.Risk || hold == RouteOrderHold.NoEscort || hold == RouteOrderHold.Refused;

        public string SaveKey => "log.orders";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("nextId", NextId);
            root.Set("minute", Minute);
            root.Set("dispatched", TotalDispatched);
            root.Set("refused", TotalRefused);
            var list = new JsonArray();
            for (int i = 0; i < _orders.Count; i++)
            {
                StandingRouteOrder o = _orders[i];
                var e = new JsonObject();
                e.Set("id", o.Id);
                e.Set("origin", o.Origin.Id);
                e.Set("target", o.Target.Id);
                e.Set("kind", (int)o.Kind);
                e.Set("active", o.Active);
                e.Set("trigger", (int)o.Trigger);
                e.Set("threshold", o.Threshold);
                e.Set("interval", o.IntervalHours);
                e.Set("combat", o.CombatHours);
                if (!double.IsNaN(o.Endurance)) e.Set("trc", double.IsPositiveInfinity(o.Endurance) ? -1 : o.Endurance);
                e.Set("maxRisk", o.MaxRisk);
                e.Set("daylight", o.DaylightOnly);
                e.Set("escort", o.RequireEscort);
                e.Set("inFlight", o.MaxInFlight);
                e.Set("reserve", o.ReserveLiters);
                e.Set("nextDue", o.NextDue);
                e.Set("lastDispatch", o.LastDispatch);
                e.Set("lastAttempt", o.LastAttempt);
                e.Set("dueSince", o.DueSince);
                e.Set("escalated", o.Escalated);
                e.Set("count", o.Dispatched);
                e.Set("refusals", o.Refusals);
                e.Set("hold", (int)o.Hold);
                e.Set("holdDetail", o.HoldDetail);
                e.Set("fill", o.Fill);
                e.Set("risk", o.Risk);
                e.Set("lastConvoy", o.LastConvoy);
                var convoys = new JsonArray();
                for (int k = 0; k < o.Convoys.Count; k++) convoys.Add(o.Convoys[k]);
                e.Set("convoys", convoys);
                list.Add(e);
            }

            root.Set("orders", list);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            _orders.Clear();
            NextId = Math.Max(1, state.GetInt("nextId", 1));
            Minute = Math.Max(0, state.GetLong("minute", 0));
            TotalDispatched = Math.Max(0, state.GetInt("dispatched", 0));
            TotalRefused = Math.Max(0, state.GetInt("refused", 0));
            JsonArray list = state.GetArray("orders", true);
            for (int i = 0; i < list.Count && _orders.Count < MaxOrders; i++)
            {
                JsonObject e = list[i].AsObject();
                int id = e.GetInt("id", 0);
                RouteNodeDefinition origin, target;
                Catalog.RouteNodes.TryGet(e.GetString("origin", string.Empty), out origin);
                Catalog.RouteNodes.TryGet(e.GetString("target", string.Empty), out target);
                int kind = e.GetInt("kind", 0);
                if (id <= 0 || Find(id) != null || !ValidOrigin(origin) || !ValidTarget(target) || origin == target || kind < 0 || kind > (int)ConvoyKind.Fuel)
                {
                    context.Warn("ORDEN PERMANENTE DE RUTA NO VÁLIDA DESCARTADA: " + id);
                    continue;
                }

                var o = new StandingRouteOrder(id, origin, target, (ConvoyKind)kind);
                o.Active = e.GetBool("active", true);
                int trigger = e.GetInt("trigger", 0);
                o.Trigger = trigger == (int)RouteOrderTrigger.Interval ? RouteOrderTrigger.Interval
                    : trigger == (int)RouteOrderTrigger.Endurance && o.CombatCapable ? RouteOrderTrigger.Endurance : RouteOrderTrigger.Threshold;
                o.CombatHours = ClampCombat(Finite(e.GetDouble("combat", DefaultCombatHours), DefaultCombatHours));
                if (e.Has("trc"))
                {
                    double trc = Finite(e.GetDouble("trc", -1), -1);
                    o.Endurance = trc < 0 ? double.PositiveInfinity : trc;
                }
                o.Threshold = ClampThreshold(Finite(e.GetDouble("threshold", DefaultThreshold), DefaultThreshold));
                o.IntervalHours = ClampInterval(e.GetInt("interval", DefaultInterval));
                o.MaxRisk = Math.Max(0, Math.Min(MaxRiskLimit, Finite(e.GetDouble("maxRisk", 0), 0)));
                o.DaylightOnly = e.GetBool("daylight", false);
                o.RequireEscort = e.GetBool("escort", false);
                o.MaxInFlight = Math.Max(1, Math.Min(MaxInFlightLimit, e.GetInt("inFlight", 1)));
                o.ReserveLiters = Math.Max(0, Math.Min(MaxReserve, Finite(e.GetDouble("reserve", 0), 0)));
                o.NextDue = Math.Max(0, e.GetLong("nextDue", 0));
                o.LastDispatch = Math.Max(-1, e.GetLong("lastDispatch", -1));
                o.LastAttempt = Math.Max(-1, e.GetLong("lastAttempt", -1));
                o.DueSince = Math.Max(-1, e.GetLong("dueSince", -1));
                o.Escalated = e.GetBool("escalated", false);
                o.Dispatched = Math.Max(0, e.GetInt("count", 0));
                o.Refusals = Math.Max(0, e.GetInt("refusals", 0));
                int hold = e.GetInt("hold", (int)RouteOrderHold.NotDue);
                o.Hold = hold >= 0 && hold <= (int)RouteOrderHold.Refused ? (RouteOrderHold)hold : RouteOrderHold.NotDue;
                o.HoldDetail = e.GetString("holdDetail", string.Empty);
                o.Fill = Math.Max(0, Finite(e.GetDouble("fill", 1), 1));
                o.Risk = Math.Max(0, Math.Min(1, Finite(e.GetDouble("risk", 0), 0)));
                o.LastConvoy = Math.Max(0, e.GetInt("lastConvoy", 0));
                JsonArray convoys = e.GetArray("convoys", true);
                for (int k = 0; k < convoys.Count && k < 16; k++)
                {
                    int number = convoys[k].AsInt();
                    if (number > 0 && !o.ConvoyList.Contains(number)) o.ConvoyList.Add(number);
                }

                _orders.Add(o);
                NextId = Math.Max(NextId, id + 1);
            }

            Revision++;
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(NextId).Add(Minute).Add(TotalDispatched).Add(TotalRefused).Add(_orders.Count);
            for (int i = 0; i < _orders.Count; i++)
            {
                StandingRouteOrder o = _orders[i];
                hasher.Add(o.Id).Add(o.Origin.Id).Add(o.Target.Id).Add((int)o.Kind).Add(o.Active).Add((int)o.Trigger).Add(o.Threshold).Add(o.IntervalHours).Add(o.CombatHours)
                    .Add(o.MaxRisk).Add(o.DaylightOnly).Add(o.RequireEscort).Add(o.MaxInFlight).Add(o.ReserveLiters).Add(o.NextDue).Add(o.LastDispatch)
                    .Add(o.LastAttempt).Add(o.DueSince).Add(o.Escalated).Add(o.Dispatched).Add(o.Refusals).Add((int)o.Hold).Add(o.HoldDetail).Add(o.Fill)
                    .Add(o.Risk).Add(o.LastConvoy).Add(o.Convoys.Count);
                for (int k = 0; k < o.Convoys.Count; k++) hasher.Add(o.Convoys[k]);
            }
        }

        /// <summary>Base Central o nudo de depósito avanzado.</summary>
        public static bool ValidOrigin(RouteNodeDefinition node) => node != null && (node.Kind == RouteNodeKind.Base || node.Kind == RouteNodeKind.Depot);

        /// <summary>Puesto avanzado (con sector) o nudo de depósito avanzado.</summary>
        public static bool ValidTarget(RouteNodeDefinition node)
            => node != null && ((node.Kind == RouteNodeKind.Outpost && node.Sector != null) || node.Kind == RouteNodeKind.Depot);

        internal static double ClampCombat(double hours)
            => Math.Max(MinCombatHours, Math.Min(MaxCombatHours, Math.Round(hours / CombatHoursStep) * CombatHoursStep));

        internal static double ClampThreshold(double value)
            => Math.Max(MinThreshold, Math.Min(MaxThreshold, Math.Round(value / ThresholdStep) * ThresholdStep));

        internal static int ClampInterval(int hours)
        {
            int best = Intervals[0];
            for (int i = 0; i < Intervals.Length; i++)
            {
                if (Math.Abs(Intervals[i] - hours) < Math.Abs(best - hours)) best = Intervals[i];
            }

            return best;
        }

        private static double Finite(double value, double fallback) => double.IsNaN(value) || double.IsInfinity(value) ? fallback : value;
    }
}
