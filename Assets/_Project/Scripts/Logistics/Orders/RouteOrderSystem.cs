using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Depots;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Logistics.Orders
{
    /// <summary>
    /// Mesa de MOVIMIENTOS (0.0.33): cada minuto, con las órdenes permanentes autorizadas y el
    /// centro de convoyes en servicio, evalúa las órdenes por prioridad. Una orden vence por
    /// existencias del destino (con lo que va en camino) bajo su mínimo o por intervalo; vencida,
    /// pasa las condiciones (convoyes en marcha, plazo entre despachos, depósito operativo, noche,
    /// riesgo de ida y vuelta, escolta lista) y despacha la orden rápida desde su origen: palés con
    /// cupo según la necesidad del puesto o gasóleo hasta lo que le falta al destino sin bajar de la
    /// reserva. Da parte de cada despacho y de cada cambio de motivo de espera, y aviso PRIORITARIO
    /// si una orden lleva 6 h vencida sin cumplirse.
    /// </summary>
    public sealed class RouteOrderSystem : SimulationSystemBase
    {
        public const string SystemId = "log.orders";

        private RouteOrderState _state;
        private ConvoyState _convoys;
        private FleetState _fleet;
        private RouteNetworkState _network;
        private DepotState _depots;
        private DockState _dock;
        private OutpostState _outposts;
        private EconomyState _economy;
        private ISectorEndurance _endurance;
        private ISectorEvacuation _evacuation;
        private readonly Dictionary<string, string> _evacText = new Dictionary<string, string>(StringComparer.Ordinal);

        // Despacho sin asignaciones en los reintentos: la orden rápida se ejecuta en el acto y no se
        // guarda, así que la mesa reutiliza la misma (con su cupo y su carga suelta) en cada intento.
        private readonly QuickConvoyCommand _dispatch = new QuickConvoyCommand(string.Empty, ConvoyKind.Pallets);
        private readonly ConvoyLoad[] _extras = new ConvoyLoad[1];
        private readonly HoldTextBuilder _text = new HoldTextBuilder();
        private int[] _quota;

        public override string Id => SystemId;

        public override string DisplayName => "MOVIMIENTOS";

        public override SimulationPhase Phase => SimulationPhase.Logistics;

        public override int Order => 11;

        protected override string Callsign => RouteOrderState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<RouteOrderState>();
            _convoys = Context.Services.Get<ConvoyState>();
            _fleet = Context.Services.Get<FleetState>();
            _network = Context.Services.Get<RouteNetworkState>();
            _economy = Context.Services.Get<EconomyState>();
            Context.Services.TryGet(out _depots);
            Context.Services.TryGet(out _dock);
            Context.Services.TryGet(out _outposts);
            Context.Services.TryGet(out _endurance);
            Context.Services.TryGet(out _evacuation);
        }

        /// <summary>Motivo de la cisterna parada: el depósito de origen no pasa de la reserva de la orden.</summary>
        public const string BelowReserve = "POR DEBAJO DE LA RESERVA";

        /// <summary>Órdenes permanentes autorizadas.</summary>
        public static bool IsUnlocked(SimulationContext context)
        {
            IUnlockQuery unlocks;
            return context.Services.TryGet(out unlocks) && unlocks.IsUnlocked(RouteOrderState.Unlock);
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (_state.Orders.Count == 0 || !IsUnlocked(Context) || !ConvoySystem.IsUnlocked(Context, _fleet)) return;
            _state.Minute++;
            for (int i = 0; i < _state.Orders.Count; i++) Evaluate(_state.Orders[i], tick);
        }

        private void Evaluate(StandingRouteOrder o, in TickContext tick)
        {
            Prune(o);
            ItemId critical;
            o.Fill = Gauge.Measure(_convoys, _depots, _dock, _fleet, o.Target, o.Kind, out critical, _outposts);
            double partsDays = double.PositiveInfinity;
            double partsWant = o.Kind == ConvoyKind.Pallets ? Gauge.PartsTopUp(_convoys, _dock, o.Target, OutpostSystem.Factor(Context), out partsDays) : 0;
            o.Endurance = o.CombatCapable && _endurance != null && _endurance.EnduranceActive ? _endurance.HoursOf(o.Target.Sector) : double.NaN;
            if (!o.Active)
            {
                Set(o, RouteOrderHold.Suspended, string.Empty);
                o.DueSince = -1;
                o.Escalated = false;
                return;
            }

            if (ConvoyNodes.Lost(Context, o.Target))
            {
                // Puesto perdido con la caída del sector (0.0.46): la orden queda en espera sin vencer.
                o.DueSince = -1;
                o.Escalated = false;
                Hold(o, RouteOrderHold.Closed, HoldText(o.Target, true));
                return;
            }

            if (_evacuation != null && o.Target.Kind == RouteNodeKind.Outpost && o.Target.Sector != null && _evacuation.IsLiftingDepot(o.Target.Sector))
            {
                // Evacuación del sector (0.0.54): su depósito se saca a Base Central; no se repone.
                o.DueSince = -1;
                o.Escalated = false;
                Hold(o, RouteOrderHold.Closed, EvacText(o.Target));
                return;
            }

            bool due = o.Trigger == RouteOrderTrigger.Interval ? _state.Minute >= o.NextDue : StockDue(o) || partsDays < OutpostState.LowDays;
            if (!due)
            {
                Set(o, RouteOrderHold.NotDue, string.Empty);
                o.DueSince = -1;
                o.Escalated = false;
                return;
            }

            if (o.DueSince < 0) o.DueSince = _state.Minute;
            if (o.Convoys.Count >= o.MaxInFlight)
            {
                Set(o, RouteOrderHold.InFlight, string.Empty);
                return;
            }

            if (o.LastDispatch >= 0 && _state.Minute - o.LastDispatch < RouteOrderState.CooldownMinutes)
            {
                Set(o, RouteOrderHold.Cooldown, string.Empty);
                return;
            }

            if (o.Hold == RouteOrderHold.Refused && o.LastAttempt >= 0 && _state.Minute - o.LastAttempt < RouteOrderState.RetryMinutes)
            {
                Escalate(o);
                return;
            }

            if (!ConvoyNodes.Open(_depots, o.Origin) || !ConvoyNodes.Open(_depots, o.Target))
            {
                RouteNodeDefinition closed = !ConvoyNodes.Open(_depots, o.Origin) ? o.Origin : o.Target;
                Hold(o, RouteOrderHold.Closed, HoldText(closed, false));
                return;
            }

            if (o.DaylightOnly && _network.Phase == DayPhase.Night)
            {
                Hold(o, RouteOrderHold.Night, "SALIDA SOLO DE DÍA");
                return;
            }

            RoutePlan plan = PlanOf(o);
            if ((plan == null || !plan.Reachable) && !(o.MaxRisk > 0 || o.RequireEscort))
            {
                // Destino sin ruta terrestre: negativa sin componer carga ni planificar de nuevo (el plan va en caché por revisión de la red).
                o.LastAttempt = _state.Minute;
                Refuse(o, ConvoyOrderResults.Label(ConvoyOrderResult.NoRoute));
                return;
            }

            if (o.MaxRisk > 0 || o.RequireEscort)
            {
                if (plan == null || !plan.Reachable)
                {
                    Hold(o, RouteOrderHold.Refused, "SIN RUTA TERRESTRE");
                    return;
                }

                o.Risk = ConvoyHazards.RoundTrip(ConvoyHazards.PathRisk(_network, plan.Legs));
                if (o.MaxRisk > 0 && o.Risk > o.MaxRisk + 1e-9)
                {
                    Hold(o, RouteOrderHold.Risk, _text.Begin().Add("RIESGO DE CONTACTO ").Percent(o.Risk).Add(" SOBRE EL LÍMITE DE ").Percent(o.MaxRisk).Text(o.HoldDetail));
                    return;
                }

                if (o.RequireEscort && !EscortReady(o, plan))
                {
                    Hold(o, RouteOrderHold.NoEscort, _text.Begin().Add("NINGUNA ESCOLTA LISTA EN ").Add(o.Origin.Callsign).Text(o.HoldDetail));
                    return;
                }
            }

            Dispatch(o, critical, partsWant, partsDays, tick);
        }

        private void Dispatch(StandingRouteOrder o, ItemId critical, double partsWant, double partsDays, in TickContext tick)
        {
            o.LastAttempt = _state.Minute;
            string origin = o.Origin.Kind == RouteNodeKind.Base ? null : o.Origin.Id;
            double keep = o.Kind == ConvoyKind.Fuel ? o.ReserveLiters + (o.Origin.Kind == RouteNodeKind.Depot ? DepotSystem.GarrisonReserve(_fleet, o.Origin) : 0) : 0;
            QuickConvoyCommand cmd = _dispatch.Reset(o.Target.Id, o.Kind, keep, origin);
            double send = 0;
            if (o.Kind == ConvoyKind.Fuel)
            {
                cmd.MaxLiters = Gauge.FuelRoom(_convoys, _depots, _fleet, o.Target);
            }
            else if (o.Target.Kind == RouteNodeKind.Outpost)
            {
                int[] quota = Gauge.PalletQuota(_convoys, _dock, o.Target, _outposts, _quota);
                if (quota != null) _quota = quota;
                cmd.PalletQuota = quota;
                ItemId parts = Gauge.PartsItem(o.Target, _economy.Catalog);
                Stockpile from = parts.IsValid ? ConvoyNodes.StockAt(_depots, _economy, o.Origin) : null;
                send = from != null ? Math.Min(partsWant, Math.Floor(from.Get(parts) + 1e-9)) : 0;
                if (send >= 1)
                {
                    _extras[0] = new ConvoyLoad(parts, send);
                    cmd.Extras = _extras;
                }

                if (cmd.PalletQuota != null && Sum(cmd.PalletQuota) == 0 && send < 1)
                {
                    if (partsWant >= 1 && o.Trigger != RouteOrderTrigger.Interval && !StockDue(o))
                    {
                        Refuse(o, NoPartsText(o));
                        return;
                    }

                    NoRoom(o);
                    return;
                }
            }

            if (o.Kind == ConvoyKind.Fuel && cmd.MaxLiters < 1)
            {
                NoRoom(o);
                return;
            }

            cmd.Execute(Context, tick);
            if (cmd.Result != ConvoyOrderResult.Done)
            {
                bool forParts = o.Trigger != RouteOrderTrigger.Interval && !StockDue(o) && partsWant >= 1 && send < 1;
                // Mismos textos que antes, compuestos sin asignar: en los reintentos el motivo suele ser el que ya tiene la orden.
                string reason = cmd.Result == ConvoyOrderResult.NoStock && forParts
                    ? NoPartsText(o)
                    : cmd.Result == ConvoyOrderResult.NoStock && o.Kind == ConvoyKind.Pallets && cmd.PalletQuota != null
                    ? _text.Begin().Add("SIN PALÉS DE LOS CALIBRES QUE CONSUME EL PUESTO EN ").Add(o.Origin.Callsign).Text(o.HoldDetail)
                    : cmd.Result == ConvoyOrderResult.NoStock && o.Kind == ConvoyKind.Fuel
                        ? _text.Begin().Add("GASÓLEO DE ").Add(o.Origin.Callsign).Add(" ").Add(BelowReserve).Add(" (").Liters(keep).Add(" L)").Text(o.HoldDetail)
                        : _text.Begin().Add(ConvoyOrderResults.Label(cmd.Result)).Add(cmd.Detail.Length > 0 ? ": " : string.Empty).Add(cmd.Detail).Text(o.HoldDetail);

                Refuse(o, reason);
                return;
            }

            o.ConvoyList.Add(cmd.Number);
            o.LastConvoy = cmd.Number;
            o.Dispatched++;
            o.LastDispatch = _state.Minute;
            if (o.Trigger == RouteOrderTrigger.Interval) o.NextDue = _state.Minute + o.IntervalHours * 60L;
            _state.TotalDispatched++;
            Context.Counters.Increment(LogisticsCounters.OrdersDispatched);
            string why = o.Trigger == RouteOrderTrigger.Interval
                ? "SERVICIO CADA " + o.IntervalHours + " H"
                : o.Trigger == RouteOrderTrigger.Endurance && !double.IsNaN(o.Endurance) && CombatDue(o)
                    ? "TIEMPO RESTANTE DE COMBATE DE " + o.Target.Sector.Callsign + " " + RouteOrders.Hours(o.Endurance) + LimitText(o) + ", MÍNIMO " + RouteOrders.Hours(o.CombatHours)
                : StockDue(o)
                    ? WhatIsLow(o, critical) + " AL " + Percent(o.Fill) + ", MÍNIMO " + Percent(o.Threshold)
                    : "REPUESTOS DE " + o.Target.Callsign + " PARA " + OutpostSystem.Days(partsDays) + ", MÍNIMO " + OutpostSystem.Days(OutpostState.LowDays);
            Set(o, RouteOrderHold.None, string.Empty);
            o.DueSince = -1;
            o.Escalated = false;
            _state.Touch();
            Report(LogChannel.Logistics, Precedence.Routine, o.Label + ": " + ConvoyState.ConvoyPrefix + cmd.Number + " EN FORMACIÓN POR " + why);
        }

        /// <summary>
        /// Vence por el destino: existencias bajo el mínimo o, con disparo por tiempo de combate (0.0.48),
        /// tiempo restante bajo las horas de la orden (por existencias si el tiempo no está en seguimiento).
        /// </summary>
        private static bool StockDue(StandingRouteOrder o) => o.Trigger == RouteOrderTrigger.Endurance ? CombatDue(o) : o.Fill + 1e-9 < o.Threshold;

        private static bool CombatDue(StandingRouteOrder o) => double.IsNaN(o.Endurance) ? o.Fill + 1e-9 < o.Threshold : o.Endurance < o.CombatHours;

        /// <summary>" (LIMITA 7.62)".</summary>
        private string LimitText(StandingRouteOrder o)
        {
            string critical = _endurance != null && !double.IsNaN(o.Endurance) ? _endurance.CriticalOf(o.Target.Sector) : string.Empty;
            return critical.Length > 0 ? " (LIMITA " + critical + ")" : string.Empty;
        }

        /// <summary>Negativa al despacho: una por episodio (los reintentos con el mismo motivo no se vuelven a contar).</summary>
        private void Refuse(StandingRouteOrder o, string reason)
        {
            if (o.Hold != RouteOrderHold.Refused || o.HoldDetail != reason)
            {
                o.Refusals++;
                _state.TotalRefused++;
            }

            Hold(o, RouteOrderHold.Refused, reason);
        }

        /// <summary>
        /// El destino no admite más carga de la orden (contando lo que va en camino). Un servicio a
        /// intervalo se da por cumplido sin convoy y se cita para el siguiente; un disparo por mínimo
        /// queda en espera con el motivo.
        /// </summary>
        private void NoRoom(StandingRouteOrder o)
        {
            string detail = _text.Begin().Add(o.Target.Kind == RouteNodeKind.Outpost ? "PUESTO " : "DEPÓSITO ").Add(o.Target.Callsign)
                .Add(o.Kind == ConvoyKind.Fuel ? " SIN HUECO PARA GASÓLEO" : " SIN HUECO PARA LOS CALIBRES QUE CONSUME").Text(o.HoldDetail);
            if (o.Trigger != RouteOrderTrigger.Interval)
            {
                Refuse(o, detail);
                return;
            }

            o.NextDue = _state.Minute + o.IntervalHours * 60L;
            o.DueSince = -1;
            o.Escalated = false;
            Set(o, RouteOrderHold.NotDue, string.Empty);
            _state.Touch();
            Report(LogChannel.Logistics, Precedence.Routine, o.Label + ": SERVICIO OMITIDO, " + detail + ". PRÓXIMO EN " + o.IntervalHours + " H");
        }

        /// <summary>"SIN REPUESTOS EN BC PARA HC" (sin asignar si es el motivo que la orden ya tiene).</summary>
        private string NoPartsText(StandingRouteOrder o)
            => _text.Begin().Add("SIN REPUESTOS EN ").Add(o.Origin.Callsign).Add(" PARA ").Add(o.Target.Callsign).Text(o.HoldDetail);

        private static int Sum(int[] values)
        {
            int n = 0;
            for (int i = 0; i < values.Length; i++) n += values[i];
            return n;
        }

        /// <summary>"7.62MM DEL PUESTO" / "GASÓLEO DEL PUESTO" / "PALÉS DEL DEPÓSITO".</summary>
        private string WhatIsLow(StandingRouteOrder o, ItemId critical)
        {
            string where = " DE " + o.Target.Callsign;
            if (o.Kind == ConvoyKind.Fuel) return "GASÓLEO" + where;
            if (o.Target.Kind == RouteNodeKind.Outpost && critical.IsValid) return _economy.Catalog[critical].Name + where;
            return "PALÉS" + where;
        }

        /// <summary>Retira los convoyes de la orden que ya descargaron o se cerraron.</summary>
        private void Prune(StandingRouteOrder o)
        {
            List<int> list = o.ConvoyList;
            for (int k = list.Count - 1; k >= 0; k--)
            {
                Convoy c = _convoys.Find(list[k]);
                if (c != null && (c.Phase == ConvoyPhase.Loading || c.Phase == ConvoyPhase.Outbound || c.Phase == ConvoyPhase.Unloading)) continue;
                list.RemoveAt(k);
            }
        }

        private RoutePlan PlanOf(StandingRouteOrder o)
        {
            if (o.Plan != null && o.PlanRevision == _network.Revision && o.PlanCriterion == _network.Criterion) return o.Plan;
            o.Plan = _network.HasNetwork ? RoutePlanner.Plan(_network, o.Origin, o.Target, RouteNetworkSystem.ReferenceSpeed(_network)) : null;
            o.PlanRevision = _network.Revision;
            o.PlanCriterion = _network.Criterion;
            return o.Plan;
        }

        private bool EscortReady(StandingRouteOrder o, RoutePlan plan)
        {
            RouteNodeDefinition home = o.Origin.Kind == RouteNodeKind.Base ? null : o.Origin;
            double need = plan.DistanceKm * 2 * ConvoyState.RangeMargin;
            for (int i = 0; i < _fleet.Units.Count; i++)
            {
                FleetUnit u = _fleet.Units[i];
                if (u.Ready && u.StationedAt(home) && u.Definition.Escort != null && u.Armed && u.RangeKm >= need) return true;
            }

            return false;
        }

        /// <summary>Texto de espera por nudo cerrado o perdido, compuesto una vez (las órdenes se evalúan cada minuto).</summary>
        private string EvacText(RouteNodeDefinition node)
        {
            string text;
            if (_evacText.TryGetValue(node.Id, out text)) return text;
            text = "SECTOR " + node.Callsign + " EN EVACUACIÓN: EL DEPÓSITO DEL PUESTO SE SACA A BASE CENTRAL";
            _evacText[node.Id] = text;
            return text;
        }

        private string HoldText(RouteNodeDefinition node, bool lost)
        {
            Dictionary<string, string> cache = lost ? _lostText : _closedText;
            string text;
            if (cache.TryGetValue(node.Id, out text)) return text;
            text = lost ? "SECTOR " + node.Callsign + " CAÍDO, PUESTO ABANDONADO" : "DEPÓSITO AVANZADO DE " + node.Callsign + " NO OPERATIVO";
            cache[node.Id] = text;
            return text;
        }

        private readonly Dictionary<string, string> _lostText = new Dictionary<string, string>();
        private readonly Dictionary<string, string> _closedText = new Dictionary<string, string>();

        private void Hold(StandingRouteOrder o, RouteOrderHold hold, string detail)
        {
            bool changed = o.Hold != hold || o.HoldDetail != detail;
            Set(o, hold, detail);
            if (changed)
            {
                Context.Counters.Increment(LogisticsCounters.OrdersHeld);
                _state.Touch();
                Report(LogChannel.Logistics, Precedence.Routine, o.Label + " EN ESPERA: " + detail);
            }

            Escalate(o);
        }

        private void Escalate(StandingRouteOrder o)
        {
            if (o.Escalated || o.DueSince < 0 || _state.Minute - o.DueSince < RouteOrderState.EscalateHours * 60L) return;
            o.Escalated = true;
            _state.Touch();
            Report(LogChannel.Logistics, Precedence.Priority, o.Label + " VENCIDA Y SIN CUMPLIR DESDE HACE " + FleetSystem.Hours(_state.Minute - o.DueSince)
                + ": " + o.HoldDetail + ". " + (o.Target.Kind == RouteNodeKind.Outpost ? "EL PUESTO " + o.Target.Callsign + " SIGUE CONSUMIENDO" : "EL DEPÓSITO " + o.Target.Callsign + " NO SE REPONE"));
        }

        private static void Set(StandingRouteOrder o, RouteOrderHold hold, string detail)
        {
            o.Hold = hold;
            o.HoldDetail = detail ?? string.Empty;
        }

        private static string Percent(double fraction) => (Math.Max(0, fraction) * 100).ToString("0", CultureInfo.InvariantCulture) + " %";

        /// <summary>
        /// Texto de espera o de negativa compuesto en un búfer reutilizado: solo se crea la cadena si
        /// no es la que la orden ya tiene. Las órdenes vencidas se evalúan cada minuto y su motivo rara
        /// vez cambia de un minuto a otro; así la espera no asigna memoria. Los números salen con el
        /// mismo formato invariante que <c>ToString</c>, de modo que el texto es idéntico al de siempre.
        /// </summary>
        private sealed class HoldTextBuilder
        {
            private char[] _chars = new char[128];
            private int _length;

            public HoldTextBuilder Begin()
            {
                _length = 0;
                return this;
            }

            public HoldTextBuilder Add(string text)
            {
                if (string.IsNullOrEmpty(text)) return this;
                Reserve(text.Length);
                text.CopyTo(0, _chars, _length, text.Length);
                _length += text.Length;
                return this;
            }

            /// <summary>Como <see cref="RouteOrderSystem.Percent"/>: "35 %".</summary>
            public HoldTextBuilder Percent(double fraction) => Number(Math.Max(0, fraction) * 100).Add(" %");

            /// <summary>Como <see cref="FleetSystem.L"/>: litros sin decimales.</summary>
            public HoldTextBuilder Liters(double liters) => Number(Math.Max(0, liters));

            /// <summary>El texto compuesto: <paramref name="current"/> si dice lo mismo; si no, una cadena nueva.</summary>
            public string Text(string current)
            {
                var composed = new ReadOnlySpan<char>(_chars, 0, _length);
                return current != null && composed.SequenceEqual(current.AsSpan()) ? current : new string(_chars, 0, _length);
            }

            /// <summary>Número entero redondeado, igual que <c>value.ToString("0", CultureInfo.InvariantCulture)</c>.</summary>
            private HoldTextBuilder Number(double value)
            {
                Reserve(32);
                int written;
                while (!value.TryFormat(new Span<char>(_chars, _length, _chars.Length - _length), out written, "0", CultureInfo.InvariantCulture))
                {
                    Array.Resize(ref _chars, _chars.Length * 2);
                }

                _length += written;
                return this;
            }

            private void Reserve(int extra)
            {
                if (_length + extra > _chars.Length) Array.Resize(ref _chars, Math.Max(_chars.Length * 2, _length + extra));
            }
        }

        /// <summary>
        /// Existencias de un destino para una carga, contando lo que ya va en camino (convoyes en
        /// carga, en marcha o descargando hacia él): la base del disparo por mínimo.
        /// </summary>
        public static class Gauge
        {
            /// <summary>Días de gasto de combate que las órdenes mantienen en las líneas solo de combate (0.0.45).</summary>
            public const double CombatDays = 7;

            /// <summary>
            /// Fracción de llenado del destino para la carga. Puesto avanzado con palés: el artículo de
            /// sostenimiento de suministro más vacío (todas las cajas si no consume ninguna); con gasóleo,
            /// el combustible. Depósito avanzado: los palés de todos los tipos o el gasóleo.
            /// </summary>
            public static double Measure(ConvoyState convoys, DepotState depots, DockState dock, FleetState fleet, RouteNodeDefinition target, ConvoyKind kind, out ItemId critical,
                OutpostState outposts = null)
            {
                critical = ItemId.None;
                if (convoys == null || target == null) return 1;
                Stockpile stock = StockOf(convoys, depots, target);
                if (stock == null) return 1;
                if (kind == ConvoyKind.Fuel)
                {
                    if (fleet == null || !fleet.HasFuelItem) return 1;
                    critical = fleet.FuelItem;
                    double cap = stock.Capacity(fleet.FuelItem);
                    return cap > 1e-9 ? (stock.Get(fleet.FuelItem) + Incoming(convoys, dock, target, fleet.FuelItem)) / cap : 1;
                }

                if (target.Kind == RouteNodeKind.Depot)
                {
                    if (dock == null) return 1;
                    double have = 0, room = 0;
                    for (int r = 0; r < dock.Rules.Count; r++)
                    {
                        ItemId pallet = dock.Rules[r].Pallet;
                        have += stock.Get(pallet) + Incoming(convoys, dock, target, pallet);
                        room += stock.Capacity(pallet);
                    }

                    return room > 1e-9 ? have / room : 1;
                }

                SectorDefinition sector = target.Sector;
                double min = double.PositiveInfinity;
                bool any = false;
                for (int i = 0; i < sector.Upkeep.Count; i++)
                {
                    ItemId item = sector.Upkeep[i].Item;
                    if (stock.Catalog[item].Category != ItemCategory.Supply) continue;
                    any = true;
                    double f = FillOf(convoys, dock, stock, target, item);
                    if (f >= min) continue;
                    min = f;
                    critical = item;
                }

                // Líneas solo de combate (0.0.45): llenado por días de gasto, hasta CombatDays.
                Outpost outpost = outposts != null ? outposts.Of(sector) : null;
                for (int i = 0; outpost != null && i < outpost.Lines.Count; i++)
                {
                    OutpostUpkeepLine line = outpost.Lines[i];
                    if (!line.CombatOnly || line.CombatPerDay <= 1e-9 || stock.Catalog[line.Item].Category != ItemCategory.Supply) continue;
                    any = true;
                    double f = (stock.Get(line.Item) + Incoming(convoys, dock, target, line.Item)) / (line.CombatPerDay * CombatDays);
                    if (f >= min) continue;
                    min = f;
                    critical = line.Item;
                }

                if (any) return Math.Min(1, min);
                double total = 0, capacity = 0;
                for (int i = 0; i < stock.Catalog.Count; i++)
                {
                    var item = new ItemId(i);
                    if (stock.Catalog[item].Category != ItemCategory.Supply) continue;
                    total += stock.Get(item) + Incoming(convoys, dock, target, item);
                    capacity += stock.Capacity(item);
                }

                return capacity > 1e-9 ? total / capacity : 1;
            }

            /// <summary>Artículo de repuestos del sostenimiento del puesto (ninguno si no consume repuestos o no es un puesto).</summary>
            public static ItemId PartsItem(RouteNodeDefinition target, ItemCatalog items)
            {
                if (target == null || target.Kind != RouteNodeKind.Outpost || target.Sector == null || items == null) return ItemId.None;
                ItemBundle upkeep = target.Sector.Upkeep;
                for (int i = 0; i < upkeep.Count; i++)
                {
                    if (items[upkeep[i].Item].Category == ItemCategory.Parts) return upkeep[i].Item;
                }

                return ItemId.None;
            }

            /// <summary>
            /// Lotes de repuestos que faltan al puesto para <see cref="RouteOrderState.PartsDays"/> días de
            /// consumo, contando lo que va en camino y sin pasar de su capacidad; en <paramref name="days"/>,
            /// los días que cubren sus existencias con lo que va en camino (infinito si no consume repuestos).
            /// </summary>
            public static double PartsTopUp(ConvoyState convoys, DockState dock, RouteNodeDefinition target, double factor, out double days)
            {
                days = double.PositiveInfinity;
                Stockpile stock = target != null && target.Kind == RouteNodeKind.Outpost && target.Sector != null && convoys != null ? convoys.Depot(target.Sector) : null;
                if (stock == null) return 0;
                ItemId parts = PartsItem(target, stock.Catalog);
                if (!parts.IsValid) return 0;
                double perDay = 0;
                ItemBundle upkeep = target.Sector.Upkeep;
                for (int i = 0; i < upkeep.Count; i++)
                {
                    if (upkeep[i].Item == parts) perDay += upkeep[i].Amount * Math.Max(0, factor);
                }

                if (perDay <= 1e-12) return 0;
                double have = stock.Get(parts) + Incoming(convoys, dock, target, parts);
                days = have / perDay;
                double want = Math.Ceiling(RouteOrderState.PartsDays * perDay - have - 1e-9);
                double room = Math.Floor(stock.Capacity(parts) - have + 1e-9);
                return Math.Max(0, Math.Min(want, room));
            }

            /// <summary>Litros que caben en el destino descontando lo que va en camino.</summary>
            public static double FuelRoom(ConvoyState convoys, DepotState depots, FleetState fleet, RouteNodeDefinition target)
            {
                Stockpile stock = StockOf(convoys, depots, target);
                if (stock == null || fleet == null || !fleet.HasFuelItem) return 0;
                double room = stock.Capacity(fleet.FuelItem) - stock.Get(fleet.FuelItem) - Incoming(convoys, null, target, fleet.FuelItem);
                return Math.Max(0, Math.Ceiling(room / 100 - 1e-9) * 100);
            }

            /// <summary>
            /// Cupo de palés por regla del muelle para un puesto: los palés enteros que caben de cada
            /// caja que consume (todas las cajas si no consume ninguna), descontando lo que va en camino.
            /// </summary>
            public static int[] PalletQuota(ConvoyState convoys, DockState dock, RouteNodeDefinition target, OutpostState outposts = null)
                => PalletQuota(convoys, dock, target, outposts, null);

            /// <summary>
            /// Como <see cref="PalletQuota(ConvoyState, DockState, RouteNodeDefinition, OutpostState)"/>, pero
            /// escribe el cupo en <paramref name="buffer"/> si tiene una casilla por regla del muelle (si no,
            /// en una tabla nueva): la mesa de movimientos lo calcula en cada intento sin asignar memoria.
            /// </summary>
            public static int[] PalletQuota(ConvoyState convoys, DockState dock, RouteNodeDefinition target, OutpostState outposts, int[] buffer)
            {
                if (dock == null || convoys == null || target == null || target.Sector == null) return null;
                Stockpile stock = convoys.Depot(target.Sector);
                if (stock == null) return null;
                SectorDefinition sector = target.Sector;
                bool any = false;
                for (int i = 0; i < sector.Upkeep.Count; i++) any |= stock.Catalog[sector.Upkeep[i].Item].Category == ItemCategory.Supply;
                Outpost outpost = outposts != null ? outposts.Of(sector) : null;
                int[] quota = buffer != null && buffer.Length == dock.Rules.Count ? buffer : new int[dock.Rules.Count];
                Array.Clear(quota, 0, quota.Length);
                for (int r = 0; r < dock.Rules.Count; r++)
                {
                    PalletRule rule = dock.Rules[r];
                    if (rule.BoxesPerPallet <= 0) continue;
                    double room = stock.Capacity(rule.Box) - stock.Get(rule.Box) - Incoming(convoys, dock, target, rule.Box);
                    OutpostUpkeepLine combat = outpost != null && !Consumes(sector, rule.Box) ? outpost.LineOf(rule.Box) : null;
                    if (combat != null && combat.CombatOnly && combat.CombatPerDay > 1e-9)
                    {
                        // Calibre solo de combate: palés enteros hasta CombatDays días de gasto, sin pasar de la capacidad.
                        double want = combat.CombatPerDay * CombatDays - stock.Get(rule.Box) - Incoming(convoys, dock, target, rule.Box);
                        int pallets = want > 1e-9 ? (int)Math.Ceiling(want / rule.BoxesPerPallet - 1e-9) : 0;
                        quota[r] = Math.Max(0, Math.Min(pallets, (int)Math.Floor(room / rule.BoxesPerPallet + 1e-9)));
                        continue;
                    }

                    if (any && !Consumes(sector, rule.Box)) continue;
                    quota[r] = Math.Max(0, (int)Math.Floor(room / rule.BoxesPerPallet + 1e-9));
                }

                return quota;
            }

            /// <summary>Existencias del nudo destino: el depósito del puesto o el del depósito avanzado.</summary>
            public static Stockpile StockOf(ConvoyState convoys, DepotState depots, RouteNodeDefinition target)
            {
                if (target == null) return null;
                if (target.Kind == RouteNodeKind.Outpost) return target.Sector != null && convoys != null ? convoys.Depot(target.Sector) : null;
                ForwardDepot depot = depots != null ? depots.At(target) : null;
                return depot != null ? depot.Stock : null;
            }

            private static double FillOf(ConvoyState convoys, DockState dock, Stockpile stock, RouteNodeDefinition target, ItemId item)
            {
                double cap = stock.Capacity(item);
                return cap > 1e-9 ? (stock.Get(item) + Incoming(convoys, dock, target, item)) / cap : 1;
            }

            private static bool Consumes(SectorDefinition sector, ItemId item)
            {
                for (int i = 0; i < sector.Upkeep.Count; i++)
                {
                    if (sector.Upkeep[i].Item == item) return true;
                }

                return false;
            }

            /// <summary>
            /// Cantidad del artículo que va camino del destino. En un puesto, los palés cuentan como
            /// las cajas en que se despaletizan; en un depósito, los palés cuentan como palés.
            /// </summary>
            public static double Incoming(ConvoyState convoys, DockState dock, RouteNodeDefinition target, ItemId item)
            {
                double n = 0;
                bool outpost = target.Kind == RouteNodeKind.Outpost;
                for (int i = 0; i < convoys.Convoys.Count; i++)
                {
                    Convoy c = convoys.Convoys[i];
                    if (c.Target != target || c.Relocate) continue;
                    if (c.Phase != ConvoyPhase.Loading && c.Phase != ConvoyPhase.Outbound && c.Phase != ConvoyPhase.Unloading) continue;
                    for (int k = 0; k < c.Cargo.Count; k++)
                    {
                        ConvoyLoad line = c.Cargo[k];
                        if (line.Item == item)
                        {
                            n += line.Amount;
                            continue;
                        }

                        if (!outpost || dock == null) continue;
                        PalletRule rule = ConvoyPlanner.RuleOf(dock, line.Item);
                        if (rule != null && rule.Box == item) n += line.Amount * rule.BoxesPerPallet;
                    }
                }

                return n;
            }
        }
    }
}
