using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Logistics.Air;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Orders;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Repair;
using Retaguardia.Logistics.Routes;
using Retaguardia.Logistics.Salvage;

namespace Retaguardia.Logistics.Chain
{
    /// <summary>
    /// Jefatura de Logística (0.0.40, fase Reporting, orden 25, tras la cadena de suministro):
    /// cada 30 minutos ejerce las competencias delegadas con las mismas órdenes que el mando
    /// (alta y ajuste de órdenes permanentes, políticas de escolta, puente aéreo, salvamento y
    /// taller, altas de vehículos), firmadas por la Jefatura y anotadas en su diario.
    /// </summary>
    public sealed class LogisticsStaffSystem : SimulationSystemBase
    {
        public const string SystemId = "log.staff";

        private LogisticsStaffState _state;
        private SupplyChainState _chain;
        private RouteOrderState _orders;
        private OutpostState _outposts;
        private ConvoyState _convoys;
        private FleetState _fleet;
        private AirliftState _air;
        private SalvageState _salvage;
        private RepairState _repair;
        private RouteNetworkState _network;
        private readonly List<int> _gone = new List<int>();

        public override string Id => SystemId;

        public override string DisplayName => "JEFATURA DE LOGÍSTICA";

        public override SimulationPhase Phase => SimulationPhase.Reporting;

        public override int Order => 25;

        protected override string Callsign => LogisticsStaffState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<LogisticsStaffState>();
            Context.Services.TryGet(out _chain);
            Context.Services.TryGet(out _orders);
            Context.Services.TryGet(out _outposts);
            Context.Services.TryGet(out _convoys);
            Context.Services.TryGet(out _fleet);
            Context.Services.TryGet(out _air);
            Context.Services.TryGet(out _salvage);
            Context.Services.TryGet(out _repair);
            Context.Services.TryGet(out _network);
        }

        public static bool IsUnlocked(SimulationContext context)
        {
            IUnlockQuery unlocks;
            return SupplyChainSystem.IsActive(context) && context.Services.TryGet(out unlocks) && unlocks.IsUnlocked(LogisticsStaffState.Unlock);
        }

        public override void Tick(in TickContext tick)
        {
            if (_chain == null || _outposts == null) return;
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!IsUnlocked(Context)) return;
            _state.Minute++;
            if (_state.Minute % 60 == 1 && _convoys != null) _state.SampleAmbushes(_convoys.TotalAmbushes);
            if (_state.Minute % LogisticsStaffState.CycleMinutes != 0) return;
            Forget();
            if (_state.DelegatedCount == 0) return;
            double factor = OutpostSystem.Factor(Context);
            if (_state.Delegated(StaffDelegation.Supply)) Supply(factor, tick);
            if (_state.Delegated(StaffDelegation.Protection)) Protection(factor, tick);
            if (_state.Delegated(StaffDelegation.Means)) Means(tick);
        }

        /// <summary>Órdenes propias que ya no existen: dejan de contar como propias.</summary>
        private void Forget()
        {
            if (_orders == null || _state.Owned.Count == 0) return;
            _gone.Clear();
            for (int kId = 0; kId < _state.Owned.Count; kId++)
            {
                int id = _state.Owned[kId];
                if (_orders.Find(id) == null) _gone.Add(id);
            }

            foreach (int id in _gone) _state.Disown(id);
        }

        private readonly List<string> _now = new List<string>();

        // ---------------------------------------------------------------- SOSTENIMIENTO

        private void Supply(double factor, in TickContext tick)
        {
            if (_orders == null || !RouteOrderSystem.IsUnlocked(Context)) return;

            // Servicio permanente que había en el último ciclo y ya no está: el mando lo dio de baja y no se repone.
            _now.Clear();
            for (int kR = 0; kR < _orders.Orders.Count; kR++)
            {
                StandingRouteOrder r = _orders.Orders[kR];
                _now.Add(_state.KeyOf(r.Target.Id, r.Kind == ConvoyKind.Fuel));
            }
            foreach (string key in _state.Services)
            {
                if (_now.Contains(key) || _state.IsVetoed(key)) continue;
                _state.Veto(key);
                _state.Note(StaffEntryKind.Veto, "EL MANDO DIO DE BAJA EL SERVICIO PERMANENTE A " + ServiceText(key) + ": LA JEFATURA NO LO REPONE");
            }

            for (int kO = 0; kO < _outposts.Outposts.Count; kO++)
            {
                Outpost o = _outposts.Outposts[kO];
                if (o.Lines.Count == 0) continue;
                bool fuel = false, dry = false;
                for (int kLine = 0; kLine < o.Lines.Count; kLine++)
                {
                    OutpostUpkeepLine line = o.Lines[kLine];
                    if (_state.Catalog.Items[line.Item].StorageClass != StorageClass.Fuel) dry = true;
                    else if (line.Charged) fuel = true;
                }

                if (dry) Ensure(o, ConvoyKind.Pallets, tick);
                if (fuel && _fleet != null && _fleet.HasFuelItem) Ensure(o, ConvoyKind.Fuel, tick);
            }

            _state.Services.Clear();
            for (int kR = 0; kR < _orders.Orders.Count; kR++)
            {
                StandingRouteOrder r = _orders.Orders[kR];
                string key = _state.KeyOf(r.Target.Id, r.Kind == ConvoyKind.Fuel);
                if (!_state.Services.Contains(key)) _state.Services.Add(key);
            }

            // Solo sus propias órdenes: las que el mando registra o conserva las gobierna el mando.
            for (int i = 0; i < _orders.Orders.Count; i++)
            {
                if (_state.Owns(_orders.Orders[i].Id)) Adjust(_orders.Orders[i], factor, tick);
            }
        }

        private string ServiceText(string key)
        {
            int bar = key.LastIndexOf('|');
            string node = bar > 0 ? key.Substring(0, bar) : key;
            RouteNodeDefinition def = null;
            for (int kN = 0; kN < _state.Catalog.RouteNodes.Count; kN++)
            {
                RouteNodeDefinition n = _state.Catalog.RouteNodes[kN];
                if (n.Id != node) continue;
                def = n;
                break;
            }

            return (def != null ? def.Callsign : node) + (key.EndsWith("|F", StringComparison.Ordinal) ? " (GASÓLEO)" : " (PALÉS)");
        }

        private void Ensure(Outpost o, ConvoyKind kind, in TickContext tick)
        {
            bool isFuel = kind == ConvoyKind.Fuel;
            for (int kR = 0; kR < _orders.Orders.Count; kR++)
            {
                StandingRouteOrder r = _orders.Orders[kR];
                if (r.Target == o.Node && r.Kind == kind) return;
            }

            if (_state.IsVetoed(_state.KeyOf(o.Node.Id, isFuel))) return;
            var cmd = new CreateRouteOrderCommand(string.Empty, o.Node.Id, kind);
            cmd.Execute(Context, tick);
            string what = o.Callsign + " (" + (isFuel ? "GASÓLEO" : "PALÉS") + ")";
            if (cmd.Result != StandingOrderResult.Done)
            {
                Refused("SIN ALTA DE ORDEN PERMANENTE PARA " + what + ": " + StandingText(cmd.Result));
                return;
            }

            _state.Own(cmd.Id);
            _state.TotalOrders++;
            Context.Counters.Increment(LogisticsCounters.StaffOrders);
            StandingRouteOrder order = _orders.Find(cmd.Id);
            string text = "ALTA DE " + (order != null ? order.Label : "ORDEN " + cmd.Id) + ": EL PUESTO NO TENÍA SERVICIO PERMANENTE";
            _state.Note(StaffEntryKind.Order, text);
            Report(LogChannel.Logistics, Precedence.Routine, text);
        }

        private void Adjust(StandingRouteOrder r, double factor, in TickContext tick)
        {
            if (!r.Active || !_state.CanAdjust(r.Id)) return;
            Outpost o = _outposts.At(r.Target);
            if (o == null || o.Lines.Count == 0) return;
            // Autonomía de lo que la orden lleva: una orden de palés no responde de la falta de gasóleo ni al revés.
            bool fuelOrder = r.Kind == ConvoyKind.Fuel;
            double days = double.PositiveInfinity;
            bool starved = false;
            for (int kLine = 0; kLine < o.Lines.Count; kLine++)
            {
                OutpostUpkeepLine line = o.Lines[kLine];
                if (!line.Charged || line.Fuel != fuelOrder) continue;
                days = Math.Min(days, o.DaysOf(line, factor));
                if (line.Low || line.Dry) starved = true;
            }

            if (double.IsPositiveInfinity(days)) return;
            bool low = days < OutpostState.LowDays;
            bool short_ = days < OutpostState.RecoverDays;

            // El motivo («PN CON 2.3 DÍAS») se compone solo si hay ajuste (0.0.82).
            switch (r.Hold)
            {
                case RouteOrderHold.Risk:
                    if (short_ && r.MaxRisk + 1e-9 < LogisticsStaffState.RiskCap)
                    {
                        string before = Percent(r.MaxRisk);
                        if (Configure(r, RouteOrderSetting.MaxRisk, 1, tick))
                        {
                            Adjusted(r, "LÍMITE DE RIESGO " + before + " › " + Percent(r.MaxRisk), Why(o, days));
                        }
                    }

                    return;
                case RouteOrderHold.NoEscort:
                    if (low && r.RequireEscort && Configure(r, RouteOrderSetting.RequireEscort, 1, tick))
                    {
                        Adjusted(r, "SALE SIN ESCOLTA POR URGENCIA", Why(o, days));
                    }

                    return;
                case RouteOrderHold.Night:
                    if (low && r.DaylightOnly && Configure(r, RouteOrderSetting.DaylightOnly, 1, tick))
                    {
                        Adjusted(r, "SALIDA TAMBIÉN DE NOCHE", Why(o, days));
                    }

                    return;
                case RouteOrderHold.InFlight:
                    if (low && r.MaxInFlight < 2 && Configure(r, RouteOrderSetting.MaxInFlight, 1, tick))
                    {
                        Adjusted(r, "SEGUNDO CONVOY EN MARCHA", Why(o, days));
                    }

                    return;
                case RouteOrderHold.Refused:
                    // Cisterna parada porque el depósito de origen no pasa de la reserva: con el puesto corto, baja la reserva (hasta 100 L).
                    if (fuelOrder && short_ && r.ReserveLiters > LogisticsStaffState.ReserveFloor + 1e-9
                        && r.HoldDetail.IndexOf(RouteOrderSystem.BelowReserve, StringComparison.Ordinal) >= 0)
                    {
                        string before = Liters(r.ReserveLiters);
                        if (Configure(r, RouteOrderSetting.Reserve, -1, tick))
                        {
                            Adjusted(r, "RESERVA DE GASÓLEO EN ORIGEN " + before + " › " + Liters(r.ReserveLiters), Why(o, days));
                        }
                    }

                    return;
            }

            if (r.Trigger == RouteOrderTrigger.Threshold && (starved || low) && r.Threshold + 1e-9 < LogisticsStaffState.ThresholdCap
                && !RouteOrderState.IsBlocking(r.Hold))
            {
                string before = Percent(r.Threshold);
                if (Configure(r, RouteOrderSetting.Threshold, 1, tick))
                {
                    Adjusted(r, "MÍNIMO DE DISPARO " + before + " › " + Percent(r.Threshold), Why(o, days));
                }

                return;
            }

            if (_state.Owns(r.Id) && r.MaxInFlight > 1 && days >= LogisticsStaffState.RelaxDays && Configure(r, RouteOrderSetting.MaxInFlight, -1, tick))
            {
                Adjusted(r, "VUELVE A UN CONVOY EN MARCHA", o.Callsign + " RECUPERADO CON " + OutpostSystem.Days(days));
            }
        }

        private static string Why(Outpost o, double days) => o.Callsign + " CON " + OutpostSystem.Days(days);

        private static string Liters(double l) => Math.Round(l).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " L";

        private bool Configure(StandingRouteOrder r, RouteOrderSetting setting, int steps, in TickContext tick)
        {
            var cmd = new ConfigureRouteOrderCommand(r.Id, setting, steps);
            cmd.Execute(Context, tick);
            return cmd.Result == StandingOrderResult.Done;
        }

        private void Adjusted(StandingRouteOrder r, string change, string why)
        {
            _state.Adjusted(r.Id);
            _state.TotalAdjustments++;
            Context.Counters.Increment(LogisticsCounters.StaffAdjustments);
            string text = r.Label + ": " + change + ". " + why;
            _state.Note(StaffEntryKind.Adjust, text);
            Report(LogChannel.Logistics, Precedence.Routine, text);
        }

        // ---------------------------------------------------------------- PROTECCIÓN

        private void Protection(double factor, in TickContext tick)
        {
            if (_air != null && _air.Policy == AirPolicy.Off && _state.PolicyReady(StaffPolicy.Air) && AirOps.IsActive(Context))
            {
                Outpost cut = null;
                for (int kO = 0; kO < _outposts.Outposts.Count; kO++)
                {
                    Outpost o = _outposts.Outposts[kO];
                    if (o.Lines.Count == 0) continue;
                    OutpostLink link = _network != null ? _network.Outpost(o.Node) : null;
                    if (link == null || !link.Isolated || o.Autonomy(factor) >= OutpostState.LowDays) continue;
                    cut = o;
                    break;
                }

                if (cut != null)
                {
                    var cmd = new SetAirPolicyCommand(AirPolicy.Isolated);
                    cmd.Execute(Context, tick);
                    if (cmd.Result == AirliftResult.Done) Policy(StaffPolicy.Air, "PUENTE AÉREO A PUESTOS AISLADOS: " + cut.Callsign + " SIN RUTA TERRESTRE Y CON "
                        + OutpostSystem.Days(cut.Autonomy(factor)));
                }
            }

            if (_convoys != null && _convoys.EscortPolicy == EscortPolicy.Never && _state.PolicyReady(StaffPolicy.Escort))
            {
                int ambushes = _state.Ambushes24h(_convoys.TotalAmbushes);
                if (ambushes >= LogisticsStaffState.AmbushAlarm)
                {
                    var cmd = new SetEscortPolicyCommand(EscortPolicy.HighRisk, _convoys.EscortsPerConvoy);
                    cmd.Execute(Context, tick);
                    if (cmd.Result == ConvoyOrderResult.Done) Policy(StaffPolicy.Escort, "ESCOLTA A LOS CONVOYES DE RIESGO ALTO: " + ambushes + " EMBOSCADAS EN 24 H");
                }
            }

            if (_salvage != null && _salvage.Policy == SalvagePolicy.Manual && _state.PolicyReady(StaffPolicy.Salvage) && SalvageSystem.IsUnlocked(Context))
            {
                SalvageSite loaded = null;
                for (int kS = 0; kS < _salvage.Sites.Count; kS++)
                {
                    SalvageSite s = _salvage.Sites[kS];
                    if (!_salvage.HasCargo(s)) continue;
                    loaded = s;
                    break;
                }

                if (loaded != null)
                {
                    var cmd = new SetSalvagePolicyCommand(SalvagePolicy.Valuable);
                    cmd.Execute(Context, tick);
                    if (cmd.Succeeded) Policy(StaffPolicy.Salvage, "SALVAMENTO DE CARGA Y RESTOS MAYORES: CARGA DE CONVOY PERDIDA EN RUTA");
                }
            }
        }

        private void Policy(StaffPolicy p, string text)
        {
            _state.SetPolicyMinute(p, _state.Minute);
            _state.TotalPolicies++;
            Context.Counters.Increment(LogisticsCounters.StaffPolicies);
            _state.Note(StaffEntryKind.Policy, text);
            Report(LogChannel.Logistics, Precedence.Routine, "POLÍTICA: " + text);
        }

        // ---------------------------------------------------------------- MEDIOS

        private void Means(in TickContext tick)
        {
            if (_repair != null && _repair.Policy == RepairPolicy.Off && _state.PolicyReady(StaffPolicy.Repair) && RepairOps.IsActive(Context))
            {
                var policy = new SetRepairPolicyCommand(RepairPolicy.Below60, true);
                policy.Execute(Context, tick);
                if (policy.Result == RepairResult.Done) Policy(StaffPolicy.Repair, "TALLER: REPARACIÓN DE CHASIS POR DEBAJO DEL 60 % Y REVISIONES PERIÓDICAS");
            }

            if (_orders == null || _fleet == null) return;
            string noUnits = ConvoyOrderResults.Label(ConvoyOrderResult.NoUnits);
            StandingRouteOrder starved = null;
            for (int kR = 0; kR < _orders.Orders.Count; kR++)
            {
                StandingRouteOrder r = _orders.Orders[kR];
                if (!r.Active || r.Hold != RouteOrderHold.Refused || !r.HoldDetail.StartsWith(noUnits, StringComparison.Ordinal)) continue;
                starved = r;
                break;
            }

            _state.NoUnitsRun = starved != null ? _state.NoUnitsRun + 1 : 0;
            if (starved == null || _state.NoUnitsRun < LogisticsStaffState.NoUnitsCycles) return;
            if (_state.Minute - _state.LastVehicle < LogisticsStaffState.VehicleCooldown) return;
            string vehicleId = starved.Kind == ConvoyKind.Fuel ? "veh.tanker" : "veh.truck6x6";
            VehicleDefinition def;
            if (!_state.Catalog.Vehicles.TryGet(vehicleId, out def)) return;
            if (_fleet.Queue.Count > 0 || _fleet.FreeSlots <= 0)
            {
                Refused("SIN ALTA DE " + def.Name + ": " + (_fleet.FreeSlots <= 0 ? "PARQUE COMPLETO" : "NAVE DE PREPARACIÓN OCUPADA"));
                return;
            }

            var cmd = new OrderVehicleCommand(vehicleId);
            cmd.Execute(Context, tick);
            if (cmd.Result != FleetOrderResult.Done)
            {
                _state.LastVehicle = _state.Minute - LogisticsStaffState.VehicleCooldown + 120;
                Refused("ALTA DE " + def.Name + " APLAZADA: " + FleetText(cmd.Result));
                return;
            }

            _state.LastVehicle = _state.Minute;
            _state.NoUnitsRun = 0;
            _state.TotalVehicles++;
            Context.Counters.Increment(LogisticsCounters.StaffVehicles);
            string text = "ALTA DE " + def.Name + " (N.º " + cmd.Ticket + "): " + starved.Label + " SIN VEHÍCULOS LISTOS DESDE HACE " + (LogisticsStaffState.NoUnitsCycles * LogisticsStaffState.CycleMinutes) + " MIN";
            _state.Note(StaffEntryKind.Vehicle, text);
            Report(LogChannel.Logistics, Precedence.Routine, text);
        }

        private void Refused(string text)
        {
            if (text == _state.LastRefusal) return;
            _state.LastRefusal = text;
            _state.TotalRefused++;
            _state.Note(StaffEntryKind.Refused, text);
        }

        private static string StandingText(StandingOrderResult r)
        {
            switch (r)
            {
                case StandingOrderResult.Full: return "CUPO DE ÓRDENES COMPLETO";
                case StandingOrderResult.Locked: return "SIN AUTORIZACIÓN";
                case StandingOrderResult.WrongNode: return "DESTINO NO VÁLIDO";
                case StandingOrderResult.Duplicate: return "YA EXISTE";
                default: return "ORDEN NO VÁLIDA";
            }
        }

        private static string FleetText(FleetOrderResult r)
        {
            switch (r)
            {
                case FleetOrderResult.NoMaterial: return "FALTA MATERIAL";
                case FleetOrderResult.NoCapacity: return "PARQUE COMPLETO";
                case FleetOrderResult.QueueFull: return "COLA DE ALTAS COMPLETA";
                case FleetOrderResult.Unauthorized: return "VEHÍCULO SIN AUTORIZAR";
                default: return "ORDEN NO VÁLIDA";
            }
        }

        private static string Percent(double v) => Math.Round(Math.Max(0, v) * 100).ToString("0", CultureInfo.InvariantCulture) + " %";
    }
}
