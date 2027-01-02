using System;
using System.Globalization;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;

namespace Retaguardia.Logistics.Orders
{
    /// <summary>Resultado de una orden sobre las órdenes permanentes de ruta.</summary>
    public enum StandingOrderResult
    {
        Invalid = 0,

        /// <summary>Órdenes permanentes sin autorizar.</summary>
        Locked = 1,

        /// <summary>Tope de órdenes alcanzado.</summary>
        Full = 2,

        /// <summary>Origen o destino no admitido (el origen es Base Central o un depósito; el destino, un puesto o un depósito).</summary>
        WrongNode = 3,

        /// <summary>Ya hay una orden con el mismo origen, destino y carga.</summary>
        Duplicate = 4,

        /// <summary>Orden inexistente.</summary>
        NotFound = 5,

        /// <summary>El ajuste no cambia nada (ya en el tope).</summary>
        NoChange = 6,

        Done = 7,
    }

    public static class StandingOrderResults
    {
        public static string Label(StandingOrderResult result)
        {
            switch (result)
            {
                case StandingOrderResult.Locked: return "ÓRDENES PERMANENTES SIN AUTORIZAR";
                case StandingOrderResult.Full: return "TOPE DE " + RouteOrderState.MaxOrders + " ÓRDENES PERMANENTES";
                case StandingOrderResult.WrongNode: return "ORIGEN O DESTINO NO ADMITIDO";
                case StandingOrderResult.Duplicate: return "ORDEN DUPLICADA";
                case StandingOrderResult.NotFound: return "ORDEN INEXISTENTE";
                case StandingOrderResult.NoChange: return "SIN CAMBIOS";
                case StandingOrderResult.Done: return "CUMPLIDA";
                default: return "ORDEN NO VÁLIDA";
            }
        }
    }

    /// <summary>
    /// Registra una orden permanente de ruta (0.0.33) entre un origen (Base Central o depósito
    /// avanzado) y un destino (puesto avanzado o depósito avanzado) para palés o gasóleo, con
    /// disparo por existencias bajo el 40 % y sin más condiciones; se ajusta después.
    /// </summary>
    public sealed class CreateRouteOrderCommand : ISimCommand
    {
        public CreateRouteOrderCommand(string origin, string target, ConvoyKind kind, RouteOrderTrigger trigger = RouteOrderTrigger.Threshold)
        {
            Origin = origin;
            Target = target;
            Kind = kind;
            Trigger = trigger;
        }

        /// <summary>Origen (vacío: Base Central; nodo, depósito o indicativo).</summary>
        public string Origin { get; }

        /// <summary>Destino (sector, nodo, depósito o indicativo).</summary>
        public string Target { get; }

        public ConvoyKind Kind { get; }

        public RouteOrderTrigger Trigger { get; }

        public string Name => "ALTA DE ORDEN PERMANENTE DE RUTA";

        public StandingOrderResult Result { get; private set; }

        /// <summary>Número de la orden registrada.</summary>
        public int Id { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            RouteOrderState state;
            FleetState fleet;
            if (!context.Services.TryGet(out state) || !context.Services.TryGet(out fleet))
            {
                Result = StandingOrderResult.Invalid;
                return;
            }

            if (!RouteOrderSystem.IsUnlocked(context))
            {
                Result = StandingOrderResult.Locked;
                return;
            }

            RouteNodeDefinition origin = ConvoyNodes.Resolve(state.Catalog, Origin, true);
            RouteNodeDefinition target = ConvoyNodes.Resolve(state.Catalog, Target, false);
            // 0.0.89: una clase de convoy fuera del catálogo se rechaza aquí, igual que la descarta el cargador del guardado.
            if (origin == null || target == null || Kind < 0 || Kind > ConvoyKind.Fuel || (Kind == ConvoyKind.Fuel && !fleet.HasFuelItem))
            {
                Result = StandingOrderResult.Invalid;
                return;
            }

            if (!RouteOrderState.ValidOrigin(origin) || !RouteOrderState.ValidTarget(target) || origin == target)
            {
                Result = StandingOrderResult.WrongNode;
                return;
            }

            if (state.Same(origin, target, Kind) != null)
            {
                Result = StandingOrderResult.Duplicate;
                return;
            }

            if (state.Orders.Count >= RouteOrderState.MaxOrders)
            {
                Result = StandingOrderResult.Full;
                return;
            }

            var order = new StandingRouteOrder(state.NextId++, origin, target, Kind)
            {
                NextDue = state.Minute,
                ReserveLiters = Kind == ConvoyKind.Fuel && origin.Kind == RouteNodeKind.Base ? RouteOrderState.DefaultBaseReserve : 0,
            };
            order.Trigger = Trigger == RouteOrderTrigger.Interval ? RouteOrderTrigger.Interval
                : Trigger == RouteOrderTrigger.Endurance && order.CombatCapable ? RouteOrderTrigger.Endurance : RouteOrderTrigger.Threshold;
            state.OrderList.Add(order);
            state.Touch();
            Id = order.Id;
            Result = StandingOrderResult.Done;
            context.Log.Routine(LogChannel.Logistics, RouteOrderState.Callsign, "ORDEN PERMANENTE REGISTRADA: " + order.Label + ". " + RouteOrders.Describe(order));
        }
    }

    /// <summary>
    /// Ajusta una orden permanente: alterna (activa, disparo, solo de día, escolta) o mueve un paso
    /// (mínimo ±10 %, intervalo, riesgo máximo ±5 %, convoyes en marcha, reserva ±50 L, prioridad).
    /// </summary>
    public sealed class ConfigureRouteOrderCommand : ISimCommand
    {
        public ConfigureRouteOrderCommand(int id, RouteOrderSetting setting, int steps = 1)
        {
            OrderId = id;
            Setting = setting;
            Steps = steps;
        }

        public int OrderId { get; }

        public RouteOrderSetting Setting { get; }

        /// <summary>Pasos (signo: sentido). Se ignora en los parámetros que alternan.</summary>
        public int Steps { get; }

        public string Name => "AJUSTE DE ORDEN PERMANENTE DE RUTA";

        public StandingOrderResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            RouteOrderState state;
            if (!context.Services.TryGet(out state))
            {
                Result = StandingOrderResult.Invalid;
                return;
            }

            StandingRouteOrder o = state.Find(OrderId);
            if (o == null)
            {
                Result = StandingOrderResult.NotFound;
                return;
            }

            string change = Apply(state, o);
            if (change == null)
            {
                Result = StandingOrderResult.NoChange;
                return;
            }

            if (Setting == RouteOrderSetting.Active || Setting == RouteOrderSetting.Trigger)
            {
                o.DueSince = -1;
                o.Escalated = false;
            }

            state.Touch();
            Result = StandingOrderResult.Done;
            context.Log.Routine(LogChannel.Logistics, RouteOrderState.Callsign, o.Label + ": " + change);
        }

        private string Apply(RouteOrderState state, StandingRouteOrder o)
        {
            int dir = Math.Sign(Steps);
            switch (Setting)
            {
                case RouteOrderSetting.Active:
                    o.Active = !o.Active;
                    if (o.Active && o.Trigger == RouteOrderTrigger.Interval) o.NextDue = Math.Max(o.NextDue, state.Minute);
                    return o.Active ? "REANUDADA" : "SUSPENDIDA";
                case RouteOrderSetting.Trigger:
                    // Existencias → intervalo → tiempo de combate (0.0.48, palés a un puesto) → existencias.
                    o.Trigger = o.Trigger == RouteOrderTrigger.Threshold ? RouteOrderTrigger.Interval
                        : o.Trigger == RouteOrderTrigger.Interval && o.CombatCapable ? RouteOrderTrigger.Endurance : RouteOrderTrigger.Threshold;
                    if (o.Trigger == RouteOrderTrigger.Interval) o.NextDue = state.Minute;
                    return RouteOrders.TriggerText(o);
                case RouteOrderSetting.CombatHours:
                {
                    if (dir == 0) return null;
                    double next = RouteOrderState.ClampCombat(o.CombatHours + Steps * RouteOrderState.CombatHoursStep);
                    if (Math.Abs(next - o.CombatHours) < 1e-9) return null;
                    o.CombatHours = next;
                    return "TIEMPO DE COMBATE MÍNIMO " + RouteOrders.Hours(next);
                }
                case RouteOrderSetting.Threshold:
                {
                    if (dir == 0) return null;
                    double next = RouteOrderState.ClampThreshold(o.Threshold + Steps * RouteOrderState.ThresholdStep);
                    if (Math.Abs(next - o.Threshold) < 1e-9) return null;
                    o.Threshold = next;
                    return "MÍNIMO " + RouteOrders.Percent(next);
                }

                case RouteOrderSetting.Interval:
                {
                    int index = Array.IndexOf(RouteOrderState.Intervals, o.IntervalHours);
                    int next = Math.Max(0, Math.Min(RouteOrderState.Intervals.Length - 1, (index < 0 ? 4 : index) + Steps));
                    if (dir == 0 || RouteOrderState.Intervals[next] == o.IntervalHours) return null;
                    int previous = o.IntervalHours;
                    o.IntervalHours = RouteOrderState.Intervals[next];
                    if (o.LastDispatch >= 0) o.NextDue = Math.Max(state.Minute, o.NextDue + (o.IntervalHours - previous) * 60L);
                    return "SERVICIO CADA " + o.IntervalHours + " H";
                }

                case RouteOrderSetting.MaxRisk:
                {
                    if (dir == 0) return null;
                    double next = Math.Max(0, Math.Min(RouteOrderState.MaxRiskLimit, Math.Round((o.MaxRisk + Steps * RouteOrderState.RiskStep) / RouteOrderState.RiskStep) * RouteOrderState.RiskStep));
                    if (Math.Abs(next - o.MaxRisk) < 1e-9) return null;
                    o.MaxRisk = next;
                    return next <= 0 ? "SIN LÍMITE DE RIESGO" : "RIESGO MÁXIMO " + RouteOrders.Percent(next) + " IDA Y VUELTA";
                }

                case RouteOrderSetting.DaylightOnly:
                    o.DaylightOnly = !o.DaylightOnly;
                    return o.DaylightOnly ? "SALIDA SOLO DE DÍA" : "SALIDA A CUALQUIER HORA";
                case RouteOrderSetting.RequireEscort:
                    o.RequireEscort = !o.RequireEscort;
                    return o.RequireEscort ? "NO SALE SIN ESCOLTA LISTA" : "ESCOLTA SEGÚN LA POLÍTICA DEL CENTRO";
                case RouteOrderSetting.MaxInFlight:
                {
                    int next = Math.Max(1, Math.Min(RouteOrderState.MaxInFlightLimit, o.MaxInFlight + Steps));
                    if (dir == 0 || next == o.MaxInFlight) return null;
                    o.MaxInFlight = next;
                    return next + (next == 1 ? " CONVOY EN MARCHA A LA VEZ" : " CONVOYES EN MARCHA A LA VEZ");
                }

                case RouteOrderSetting.Reserve:
                {
                    if (dir == 0 || o.Kind != ConvoyKind.Fuel) return null;
                    double next = Math.Max(0, Math.Min(RouteOrderState.MaxReserve, o.ReserveLiters + Steps * RouteOrderState.ReserveStep));
                    if (Math.Abs(next - o.ReserveLiters) < 1e-9) return null;
                    o.ReserveLiters = next;
                    return "RESERVA EN " + o.Origin.Callsign + " " + FleetSystem.L(next) + " L";
                }

                case RouteOrderSetting.Priority:
                {
                    int index = state.OrderList.IndexOf(o);
                    int next = Math.Max(0, Math.Min(state.OrderList.Count - 1, index - Steps));
                    if (dir == 0 || next == index) return null;
                    state.OrderList.RemoveAt(index);
                    state.OrderList.Insert(next, o);
                    return "PRIORIDAD " + (next + 1) + " DE " + state.OrderList.Count;
                }
            }

            return null;
        }
    }

    /// <summary>Anula una orden permanente; sus convoyes en marcha siguen su servicio.</summary>
    public sealed class DeleteRouteOrderCommand : ISimCommand
    {
        public DeleteRouteOrderCommand(int id)
        {
            OrderId = id;
        }

        public int OrderId { get; }

        public string Name => "BAJA DE ORDEN PERMANENTE DE RUTA";

        public StandingOrderResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            RouteOrderState state;
            if (!context.Services.TryGet(out state))
            {
                Result = StandingOrderResult.Invalid;
                return;
            }

            StandingRouteOrder o = state.Find(OrderId);
            if (o == null)
            {
                Result = StandingOrderResult.NotFound;
                return;
            }

            state.OrderList.Remove(o);
            state.Touch();
            Result = StandingOrderResult.Done;
            context.Log.Routine(LogChannel.Logistics, RouteOrderState.Callsign, "ORDEN PERMANENTE ANULADA: " + o.Label + " TRAS " + o.Dispatched
                + (o.Dispatched == 1 ? " CONVOY DESPACHADO" : " CONVOYES DESPACHADOS"));
        }
    }

    /// <summary>Textos de mando de las órdenes permanentes.</summary>
    public static class RouteOrders
    {
        /// <summary>"CUANDO BAJE DEL 40 %" / "CADA 6 H".</summary>
        public static string TriggerText(StandingRouteOrder o)
            => o.Trigger == RouteOrderTrigger.Interval ? "SERVICIO CADA " + o.IntervalHours + " H"
                : o.Trigger == RouteOrderTrigger.Endurance ? "CUANDO EL TIEMPO RESTANTE DE COMBATE DE " + o.Target.Sector.Callsign + " BAJE DE " + Hours(o.CombatHours)
                : "CUANDO " + Subject(o) + " BAJE DEL " + Percent(o.Threshold);

        /// <summary>Horas de fuego: "7 H 20 MIN", "45 MIN", "31 H", "SIN LÍMITE" (0.0.48).</summary>
        public static string Hours(double hours)
        {
            if (double.IsNaN(hours)) return "SIN SEGUIMIENTO";
            if (double.IsPositiveInfinity(hours)) return "SIN LÍMITE";
            double minutes = Math.Max(0, Math.Floor(hours * 60));
            if (minutes < 60) return minutes.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " MIN";
            if (hours >= 10) return Math.Floor(hours).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " H";
            long h = (long)(minutes / 60), m = (long)(minutes % 60);
            return h + " H" + (m > 0 ? " " + m + " MIN" : string.Empty);
        }

        /// <summary>"EL SUMINISTRO DEL PUESTO", "EL GASÓLEO DEL DEPÓSITO"…</summary>
        public static string Subject(StandingRouteOrder o)
        {
            string where = o.Target.Kind == RouteNodeKind.Depot ? "DEL DEPÓSITO" : "DEL PUESTO";
            return (o.Kind == ConvoyKind.Fuel ? "EL GASÓLEO " : o.Target.Kind == RouteNodeKind.Depot ? "LA EXISTENCIA DE PALÉS " : "EL SUMINISTRO ") + where;
        }

        /// <summary>"PALÉS SEGÚN NECESIDAD CUANDO EL SUMINISTRO DEL PUESTO BAJE DEL 40 % · SIN LÍMITE DE RIESGO · 1 CONVOY EN MARCHA".</summary>
        public static string Describe(StandingRouteOrder o)
        {
            string load = o.Kind == ConvoyKind.Fuel
                ? "GASÓLEO HASTA LLENAR, RESERVA EN " + o.Origin.Callsign + " " + FleetSystem.L(o.ReserveLiters) + " L"
                : o.Target.Kind == RouteNodeKind.Outpost ? "PALÉS SEGÚN NECESIDAD Y REPUESTOS PARA " + RouteOrderState.PartsDays + " DÍAS" : "PALÉS DE LA ORDEN RÁPIDA";
            return load + " " + TriggerText(o) + " · " + ConditionsText(o);
        }

        /// <summary>"SIN LÍMITE DE RIESGO · DE DÍA · CON ESCOLTA · 1 CONVOY EN MARCHA".</summary>
        public static string ConditionsText(StandingRouteOrder o)
        {
            string risk = o.MaxRisk > 0 ? "RIESGO MÁXIMO " + Percent(o.MaxRisk) : "SIN LÍMITE DE RIESGO";
            return risk + (o.DaylightOnly ? " · SOLO DE DÍA" : string.Empty) + (o.RequireEscort ? " · CON ESCOLTA" : string.Empty) + " · "
                + o.MaxInFlight + (o.MaxInFlight == 1 ? " CONVOY EN MARCHA" : " CONVOYES EN MARCHA");
        }

        /// <summary>"EN ESPERA: NOCHE", "SIN VENCER", "CUMPLIDA: CONVOY 14"…</summary>
        public static string HoldText(StandingRouteOrder o)
        {
            switch (o.Hold)
            {
                case RouteOrderHold.None: return o.LastConvoy > 0 ? "CUMPLIDA: " + ConvoyState.ConvoyPrefix + o.LastConvoy : "CUMPLIDA";
                case RouteOrderHold.Suspended: return "SUSPENDIDA";
                case RouteOrderHold.NotDue: return "SIN VENCER";
                case RouteOrderHold.InFlight: return o.Convoys.Count == 1 ? "CONVOY EN CAMINO" : o.Convoys.Count + " CONVOYES EN CAMINO";
                case RouteOrderHold.Cooldown: return "PLAZO ENTRE DESPACHOS";
                default: return "EN ESPERA: " + o.HoldDetail;
            }
        }

        public static string Percent(double fraction) => (Math.Max(0, fraction) * 100).ToString("0", CultureInfo.InvariantCulture) + " %";

        /// <summary>El mismo texto que <see cref="TriggerText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.92).</summary>
        public static TextComposer AddTriggerText(TextComposer into, StandingRouteOrder o)
        {
            if (o.Trigger == RouteOrderTrigger.Interval) return into.Add("SERVICIO CADA ").Add(o.IntervalHours).Add(" H");
            if (o.Trigger == RouteOrderTrigger.Endurance)
                return AddHours(into.Add("CUANDO EL TIEMPO RESTANTE DE COMBATE DE ").Add(o.Target.Sector.Callsign).Add(" BAJE DE "), o.CombatHours);
            return AddPercent(AddSubject(into.Add("CUANDO "), o).Add(" BAJE DEL "), o.Threshold);
        }

        /// <summary>El mismo texto que <see cref="Hours"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.92).</summary>
        public static TextComposer AddHours(TextComposer into, double hours)
        {
            if (double.IsNaN(hours)) return into.Add("SIN SEGUIMIENTO");
            if (double.IsPositiveInfinity(hours)) return into.Add("SIN LÍMITE");
            double minutes = Math.Max(0, Math.Floor(hours * 60));
            if (minutes < 60) return into.Add(minutes, "0").Add(" MIN");
            if (hours >= 10) return into.Add(Math.Floor(hours), "0").Add(" H");
            long h = (long)(minutes / 60), m = (long)(minutes % 60);
            into.Add(h).Add(" H");
            return m > 0 ? into.Add(' ').Add(m).Add(" MIN") : into;
        }

        /// <summary>El mismo texto que <see cref="Subject"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.92).</summary>
        public static TextComposer AddSubject(TextComposer into, StandingRouteOrder o)
        {
            bool depot = o.Target.Kind == RouteNodeKind.Depot;
            into.Add(o.Kind == ConvoyKind.Fuel ? "EL GASÓLEO " : depot ? "LA EXISTENCIA DE PALÉS " : "EL SUMINISTRO ");
            return into.Add(depot ? "DEL DEPÓSITO" : "DEL PUESTO");
        }

        /// <summary>El mismo texto que <see cref="ConditionsText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.92).</summary>
        public static TextComposer AddConditionsText(TextComposer into, StandingRouteOrder o)
        {
            if (o.MaxRisk > 0) AddPercent(into.Add("RIESGO MÁXIMO "), o.MaxRisk);
            else into.Add("SIN LÍMITE DE RIESGO");
            if (o.DaylightOnly) into.Add(" · SOLO DE DÍA");
            if (o.RequireEscort) into.Add(" · CON ESCOLTA");
            return into.Add(" · ").Add(o.MaxInFlight).Add(o.MaxInFlight == 1 ? " CONVOY EN MARCHA" : " CONVOYES EN MARCHA");
        }

        /// <summary>El mismo texto que <see cref="HoldText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.92).</summary>
        public static TextComposer AddHoldText(TextComposer into, StandingRouteOrder o)
        {
            switch (o.Hold)
            {
                case RouteOrderHold.None: return o.LastConvoy > 0 ? into.Add("CUMPLIDA: ").Add(ConvoyState.ConvoyPrefix).Add(o.LastConvoy) : into.Add("CUMPLIDA");
                case RouteOrderHold.Suspended: return into.Add("SUSPENDIDA");
                case RouteOrderHold.NotDue: return into.Add("SIN VENCER");
                case RouteOrderHold.InFlight: return o.Convoys.Count == 1 ? into.Add("CONVOY EN CAMINO") : into.Add(o.Convoys.Count).Add(" CONVOYES EN CAMINO");
                case RouteOrderHold.Cooldown: return into.Add("PLAZO ENTRE DESPACHOS");
                default: return into.Add("EN ESPERA: ").Add(o.HoldDetail);
            }
        }

        /// <summary>El mismo texto que <see cref="Percent"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.92).</summary>
        public static TextComposer AddPercent(TextComposer into, double fraction) => into.Add(Math.Max(0, fraction) * 100, "0").Add(" %");
    }
}
