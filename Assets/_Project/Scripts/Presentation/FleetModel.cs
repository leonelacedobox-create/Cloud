using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;
using Retaguardia.Logistics.Fleet;

namespace Retaguardia.Presentation
{
    /// <summary>Unidad del parque móvil tal como la muestra el panel FLOTA.</summary>
    public sealed class FleetUnitRow
    {
        public int Serial { get; internal set; }

        public string Callsign { get; internal set; } = string.Empty;

        public string TypeName { get; internal set; } = string.Empty;

        /// <summary>"LISTO", "REPOSTANDO 35 %", "EN SERVICIO: CONVOY 4"…</summary>
        public string StatusText { get; internal set; } = string.Empty;

        /// <summary>"DEPÓSITO 80/80 L · AUTONOMÍA 571 KM".</summary>
        public string FuelText { get; internal set; } = string.Empty;

        /// <summary>"1240 KM · 3 SALIDAS · CHASIS 92 %".</summary>
        public string RecordText { get; internal set; } = string.Empty;

        /// <summary>"DOTACIÓN 6/8 CAJAS 7.62MM · POTENCIA DE FUEGO 1.0" (vacío sin perfil de escolta; 0.0.31).</summary>
        public string AmmoText { get; internal set; } = string.Empty;

        /// <summary>Fracción de la dotación de munición a bordo (1 sin perfil de escolta).</summary>
        public double AmmoFill { get; internal set; } = 1;

        /// <summary>Unidad con perfil de escolta.</summary>
        public bool Escort { get; internal set; }

        /// <summary>Unidad con perfil de escolta por debajo de la dotación mínima para salir.</summary>
        public bool AmmoLow { get; internal set; }

        public double FuelFill { get; internal set; }

        public double ConditionFill { get; internal set; }

        public bool Ready { get; internal set; }

        public bool Refueling { get; internal set; }

        public bool Assigned { get; internal set; }

        public bool Unserviceable { get; internal set; }

        public bool CanDecommission { get; internal set; }

        /// <summary>Destacada en un depósito avanzado (0.0.32).</summary>
        public bool Stationed { get; internal set; }

        /// <summary>"DESTACADO EN DIN" / "PARQUE DE BASE CENTRAL".</summary>
        public string HomeText { get; internal set; } = string.Empty;

        /// <summary>"EL DESGUACE RECUPERA: …".</summary>
        public string SalvageText { get; internal set; } = string.Empty;
    }

    /// <summary>Tipo de vehículo del catálogo con su situación para el alta.</summary>
    public sealed class FleetTypeRow
    {
        public string Id { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        public string Code { get; internal set; } = string.Empty;

        /// <summary>"800 KG · 4 POS · 70 KM/H · 14 L/100 KM · DEPÓSITO 80 L".</summary>
        public string SpecText { get; internal set; } = string.Empty;

        /// <summary>"150 CHATARRA, 10 REPUESTOS · MONTAJE 4 H".</summary>
        public string CostText { get; internal set; } = string.Empty;

        /// <summary>"EN PARQUE 2 · EN PREPARACIÓN 1".</summary>
        public string CountText { get; internal set; } = string.Empty;

        public bool Authorized { get; internal set; }

        public bool CanOrder { get; internal set; }

        /// <summary>Motivo por el que no se puede ordenar el alta (vacío si se puede).</summary>
        public string BlockText { get; internal set; } = string.Empty;

        public string Description { get; internal set; } = string.Empty;
    }

    /// <summary>Alta en cola o en montaje.</summary>
    public sealed class FleetOrderRow
    {
        public int Ticket { get; internal set; }

        public string Name { get; internal set; } = string.Empty;

        /// <summary>"NAVE 1 · 45 % · QUEDAN 6 H 36 MIN" o "EN ESPERA · ALTA ESTIMADA EN 14 H".</summary>
        public string Text { get; internal set; } = string.Empty;

        public double Progress { get; internal set; }

        public bool InBay { get; internal set; }

        /// <summary>"SE RECUPERA: …" al cancelar.</summary>
        public string RefundText { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// Panel FLOTA de la pestaña LOGÍSTICA (0.0.27): plazas, naves y surtidor del parque móvil;
    /// unidades con su estado, depósito y chasis; tipos de vehículo con coste, autorización y
    /// motivo de bloqueo del alta; cola de altas con progreso y alta estimada.
    /// </summary>
    public sealed class FleetModel
    {
        private readonly List<FleetUnitRow> _units = new List<FleetUnitRow>();
        private readonly List<FleetTypeRow> _types = new List<FleetTypeRow>();
        private readonly List<FleetOrderRow> _orders = new List<FleetOrderRow>();
        private readonly double[] _bayFree = new double[FleetState.MaxBays];
        private int _shape = -1;
        private readonly RefreshGate _gate = new RefreshGate();

        public bool Visible { get; private set; }

        /// <summary>Sin unidades listas o sin gasóleo para repostar.</summary>
        public bool Alert { get; private set; }

        /// <summary>"PARQUE MÓVIL: 3/6 PLAZAS · 1 NAVE DE PREPARACIÓN · SURTIDOR 20 L/MIN".</summary>
        public string StatusText { get; private set; } = string.Empty;

        public string FuelText { get; private set; } = string.Empty;

        /// <summary>"LISTOS 3/3 · CAPACIDAD LISTA 6.6 T / 20 POSICIONES".</summary>
        public string LiftText { get; private set; } = string.Empty;

        /// <summary>Vehículos adscritos a servicios fijos del parque (fuera de la flota de convoyes).</summary>
        public string AttachedText { get; private set; } = string.Empty;

        public string SummaryText { get; private set; } = string.Empty;

        public IReadOnlyList<FleetUnitRow> Units => _units;

        public IReadOnlyList<FleetTypeRow> Types => _types;

        public IReadOnlyList<FleetOrderRow> Orders => _orders;

        /// <summary>Cambia cuando cambia el número de filas (la vista reconstruye sus líneas).</summary>
        public int StructureRevision { get; private set; }

        public void Refresh(GameManager game)
        {
            FleetState state;
            EconomyState economy;
            if (game == null || !game.Context.Services.TryGet(out state) || !state.HasFleet || !game.Context.Services.TryGet(out economy))
            {
                Visible = false;
                _gate.Reset();
                return;
            }

            Visible = FleetSystem.IsUnlocked(game.Context) && state.Issued;
            if (!Visible)
            {
                _gate.Reset();
                return;
            }

            // Puerta de refresco (0.0.89): la firma común de la logística.
            _gate.Begin(game);
            LogisticsSignature.Add(_gate, game.Context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            SimulationContext context = game.Context;
            BindUnits(state);
            BindTypes(context, state, economy);
            BindOrders(state);
            int shape = (_units.Count * 1000 + _types.Count) * 100 + _orders.Count;
            if (shape != _shape)
            {
                _shape = shape;
                StructureRevision++;
            }

            int ready = state.ReadyCount;
            Alert = state.DryAlerted || (state.Units.Count > 0 && ready == 0);
            StatusText = "PARQUE MÓVIL: " + state.Occupied + "/" + state.Capacity + " PLAZAS · " + state.Bays
                + (state.Bays == 1 ? " NAVE DE PREPARACIÓN" : " NAVES DE PREPARACIÓN") + " · SURTIDOR " + F0(state.PumpRate) + " L/MIN";
            double liters, capacity;
            state.TankTotals(out liters, out capacity);
            string tanks = "EN DEPÓSITOS " + F0(liters) + "/" + F0(capacity) + " L";
            if (state.OwnFuel)
            {
                // Los litros enteros: el panel no recompone por cada fracción que quemen los grupos electrógenos.
                FuelText = "REPOSTAJE DEL DEPÓSITO DE BASE CENTRAL: " + F0(economy.Base.View(state.FuelItem, Stockpile.Whole)) + " L DISPONIBLES · " + tanks
                    + (state.DryAlerted ? " · SIN GASÓLEO PARA REPOSTAR" : string.Empty);
            }
            else
            {
                FuelText = "REPOSTAJE ABASTECIDO POR EL ALTO MANDO · " + tanks;
            }

            double payload;
            int slots;
            state.ReadyLift(out payload, out slots);
            LiftText = "LISTOS " + ready + "/" + state.Units.Count + " · CAPACIDAD LISTA " + FleetSystem.Tonnes(payload) + " / " + slots + " POSICIONES";
            AttachedText = AttachedOf(context, state);
            SummaryText = "EN CAMPAÑA: " + state.TotalAcquired + (state.TotalAcquired == 1 ? " ALTA · " : " ALTAS · ") + state.TotalDecommissioned
                + (state.TotalDecommissioned == 1 ? " BAJA · " : " BAJAS · ") + F0(state.FuelDrawn) + " L DEL DEPÓSITO PROPIO · "
                + F0(state.FuelSupplied) + " L DEL ALTO MANDO";
        }

        private void BindUnits(FleetState state)
        {
            int n = state.Units.Count;
            while (_units.Count < n) _units.Add(new FleetUnitRow());
            if (_units.Count > n) _units.RemoveRange(n, _units.Count - n);
            for (int i = 0; i < n; i++)
            {
                FleetUnit u = state.Units[i];
                FleetUnitRow row = _units[i];
                row.Serial = u.Serial;
                row.Callsign = u.Callsign;
                row.TypeName = u.Definition.Name;
                row.Ready = u.Ready;
                row.Refueling = u.Refueling;
                row.Assigned = u.Status == FleetUnitStatus.Assigned;
                row.Unserviceable = u.Unserviceable;
                row.FuelFill = u.FuelFraction;
                row.ConditionFill = u.Condition;
                row.StatusText = StatusOf(u);
                string range = double.IsInfinity(u.RangeKm) ? string.Empty : " · AUTONOMÍA " + F0(u.RangeKm) + " KM";
                row.FuelText = "DEPÓSITO " + F0(u.Fuel) + "/" + F0(u.TankLiters) + " L" + range;
                row.RecordText = F0(u.Odometer) + " KM · " + u.Trips + (u.Trips == 1 ? " SALIDA" : " SALIDAS") + " · CHASIS " + FleetSystem.Percent(u.Condition);
                EscortProfile escort = u.Definition.Escort;
                row.Escort = escort != null;
                row.AmmoFill = u.AmmoFraction;
                row.AmmoLow = escort != null && u.AmmoFraction + 1e-9 < FleetState.ReadyAmmoFraction;
                row.AmmoText = escort != null
                    ? "DOTACIÓN " + F0(Math.Floor(u.Ammo + 1e-9)) + "/" + u.Loadout + " " + state.Catalog.Items[escort.Ammo].Name + " · POTENCIA DE FUEGO "
                        + escort.Firepower.ToString("0.0", CultureInfo.InvariantCulture)
                    : string.Empty;
                row.CanDecommission = u.Status == FleetUnitStatus.InBase && !u.Stationed;
                row.Stationed = u.Stationed;
                row.HomeText = u.Stationed ? "DESTACADO EN " + u.Home.Callsign : "PARQUE DE BASE CENTRAL";
                row.SalvageText = "EL DESGUACE RECUPERA: " + FleetState.Salvage(u).Describe(state.Catalog.Items);
            }
        }

        internal static string StatusOf(FleetUnit u)
        {
            switch (u.Status)
            {
                case FleetUnitStatus.Assigned: return "EN SERVICIO: " + u.Assignment;
                case FleetUnitStatus.Workshop: return "EN TALLER";
            }

            string at = u.Stationed ? "EN " + u.Home.Callsign : "EN BASE";
            if (u.Unserviceable) return at + " · CHASIS FUERA DE SERVICIO";
            if (!u.Refueling && !u.Rearming) return u.Ready ? (u.Stationed ? "LISTO EN " + u.Home.Callsign : "LISTO") : at;
            var sb = new StringBuilder(u.Ready ? (u.Stationed ? "LISTO EN " + u.Home.Callsign + " · " : "LISTO · ") : u.Stationed ? at + " · " : string.Empty);
            if (u.Refueling) sb.Append("REPOSTANDO ").Append(FleetSystem.Percent(u.FuelFraction));
            if (u.Rearming) sb.Append(u.Refueling ? " · " : string.Empty).Append("REMUNICIONANDO ").Append(ConvoyModel.AmmoOf(u));
            return sb.ToString();
        }

        private void BindTypes(SimulationContext context, FleetState state, EconomyState economy)
        {
            DefinitionTable<VehicleDefinition> vehicles = state.Catalog.Vehicles;
            while (_types.Count < vehicles.Count) _types.Add(new FleetTypeRow());
            if (_types.Count > vehicles.Count) _types.RemoveRange(vehicles.Count, _types.Count - vehicles.Count);
            for (int i = 0; i < vehicles.Count; i++)
            {
                VehicleDefinition v = vehicles[i];
                FleetTypeRow row = _types[i];
                row.Id = v.Id;
                row.Name = v.Name;
                row.Code = v.Code;
                row.Description = v.Description;
                row.SpecText = SpecOf(v);
                row.CostText = v.Cost.Describe(state.Catalog.Items) + " · MONTAJE " + FleetSystem.Hours(Math.Max(1, v.BuildHours * 60));
                int count = state.Count(v);
                int ordered = state.Ordered(v);
                row.CountText = "EN PARQUE " + count + (ordered > 0 ? " · EN PREPARACIÓN " + ordered : string.Empty);
                row.Authorized = FleetSystem.Authorized(context, v);
                row.BlockText = BlockOf(state, economy, v, row.Authorized);
                row.CanOrder = row.BlockText.Length == 0;
            }
        }

        private static string BlockOf(FleetState state, EconomyState economy, VehicleDefinition v, bool authorized)
        {
            if (!authorized)
            {
                UnlockDefinition unlock;
                return "REQUIERE AUTORIZACIÓN: " + (state.Catalog.Unlocks.TryGet(v.Unlock, out unlock) ? unlock.Name : v.Unlock);
            }

            if (state.FreeSlots <= 0) return "PARQUE COMPLETO (" + state.Occupied + "/" + state.Capacity + " PLAZAS)";
            if (state.Queue.Count >= FleetState.MaxQueue) return "COLA DE ALTAS COMPLETA";
            if (!economy.Base.CanAfford(v.Cost)) return "MATERIAL INSUFICIENTE";
            return string.Empty;
        }

        /// <summary>"800 KG · 4 POS · 70 KM/H · 14 L/100 KM · DEPÓSITO 80 L · BLINDAJE 5 %".</summary>
        public static string SpecOf(VehicleDefinition v)
        {
            var sb = new StringBuilder();
            if (v.Cargo == CargoRestriction.None) sb.Append("SIN CARGA");
            else sb.Append(v.Cargo == CargoRestriction.LiquidOnly ? F0(v.PayloadKg) + " L DE CARGA LÍQUIDA" : FleetSystem.Tonnes(v.PayloadKg) + " · " + v.CargoSlots + " POS");
            sb.Append(" · ").Append(F0(v.SpeedKmh)).Append(" KM/H · ").Append(F0(v.FuelPer100Km)).Append(" L/100 KM · DEPÓSITO ").Append(F0(v.TankLiters)).Append(" L");
            if (v.Armor >= 0.1) sb.Append(" · BLINDAJE ").Append(FleetSystem.Percent(v.Armor));
            if (v.Airborne) sb.Append(" · AÉREO");
            if (v.Escort != null)
            {
                sb.Append(" · POTENCIA DE FUEGO ").Append(v.Escort.Firepower.ToString("0.0", CultureInfo.InvariantCulture)).Append(" · DOTACIÓN ")
                    .Append(v.Escort.Loadout).Append(" CAJAS");
            }

            return sb.ToString();
        }

        private void BindOrders(FleetState state)
        {
            int n = state.Queue.Count;
            while (_orders.Count < n) _orders.Add(new FleetOrderRow());
            if (_orders.Count > n) _orders.RemoveRange(n, _orders.Count - n);
            int bays = Math.Max(1, Math.Min(_bayFree.Length, state.Bays));
            for (int b = 0; b < _bayFree.Length; b++) _bayFree[b] = 0;
            for (int i = 0; i < n; i++)
            {
                FleetOrder q = state.Queue[i];
                FleetOrderRow row = _orders[i];
                row.Ticket = q.Ticket;
                row.Name = q.Definition.Name;
                row.Progress = q.Progress;
                row.InBay = i < bays;
                row.RefundText = "SE RECUPERA: " + FleetState.Refund(q).Describe(state.Catalog.Items);
                int bay = 0;
                for (int b = 1; b < bays; b++)
                {
                    if (_bayFree[b] < _bayFree[bay]) bay = b;
                }

                double eta = _bayFree[bay] + q.Remaining;
                _bayFree[bay] = eta;
                row.Text = row.InBay
                    ? "NAVE " + (bay + 1) + " · " + FleetSystem.Percent(q.Progress) + " · QUEDAN " + FleetSystem.Hours(q.Remaining)
                    : "EN ESPERA DE NAVE · ALTA ESTIMADA EN " + FleetSystem.Hours(eta);
            }
        }

        private static string AttachedOf(SimulationContext context, FleetState state)
        {
            IUnlockQuery unlocks;
            context.Services.TryGet(out unlocks);
            var sb = new StringBuilder();
            foreach (MotorPoolDutyDefinition d in state.Catalog.MotorPool)
            {
                if (!string.IsNullOrEmpty(d.RequiredUnlock) && (unlocks == null || !unlocks.IsUnlocked(d.RequiredUnlock))) continue;
                sb.Append(sb.Length == 0 ? string.Empty : ", ").Append(d.Name).Append(" (").Append(d.Vehicle.Name).Append(')');
            }

            return sb.Length == 0 ? string.Empty : "ADSCRITOS A SERVICIOS FIJOS, FUERA DE LA FLOTA DE CONVOYES: " + sb;
        }

        /// <summary>Ordena el alta del tipo de la fila.</summary>
        public static OrderVehicleCommand Order(GameManager game, FleetTypeRow type)
        {
            if (game == null || type == null || game.State != GameState.Running) return null;
            var cmd = new OrderVehicleCommand(type.Id);
            game.Enqueue(cmd);
            return cmd;
        }

        public static CancelVehicleOrderCommand Cancel(GameManager game, FleetOrderRow order)
        {
            if (game == null || order == null || game.State != GameState.Running) return null;
            var cmd = new CancelVehicleOrderCommand(order.Ticket);
            game.Enqueue(cmd);
            return cmd;
        }

        public static DecommissionVehicleCommand Decommission(GameManager game, FleetUnitRow unit)
        {
            if (game == null || unit == null || game.State != GameState.Running) return null;
            var cmd = new DecommissionVehicleCommand(unit.Serial);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>"FLOTA: 3 VEHÍCULOS (2 LIG, 1 TTE) · 3 LISTOS · 1 ALTA EN PREPARACIÓN".</summary>
        public static string DashboardText(GameManager game) => AddDashboardText(new TextComposer(), game).ToString();

        /// <summary>El mismo texto que <see cref="DashboardText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.89).</summary>
        public static TextComposer AddDashboardText(TextComposer into, GameManager game)
        {
            FleetState state;
            if (game == null || !game.Context.Services.TryGet(out state) || !state.HasFleet || !state.Issued || !FleetSystem.IsUnlocked(game.Context)) return into;
            into.Add("FLOTA: ").Add(state.Units.Count).Add(state.Units.Count == 1 ? " VEHÍCULO" : " VEHÍCULOS");
            FleetSystem.AddComposition(into, state);
            into.Add(" · ").Add(state.ReadyCount).Add(" LISTOS");
            int assigned = state.Count(FleetUnitStatus.Assigned);
            if (assigned > 0) into.Add(" · ").Add(assigned).Add(" EN SERVICIO");
            if (state.Queue.Count > 0) into.Add(" · ").Add(state.Queue.Count).Add(state.Queue.Count == 1 ? " ALTA EN PREPARACIÓN" : " ALTAS EN PREPARACIÓN");
            if (state.DryAlerted) into.Add(" · SIN GASÓLEO PARA REPOSTAR");
            return into;
        }

        public static bool DashboardAlert(GameManager game)
        {
            FleetState state;
            if (game == null || !game.Context.Services.TryGet(out state) || !state.Issued) return false;
            return state.DryAlerted || (state.Units.Count > 0 && state.ReadyCount == 0);
        }

        private static string F0(double v) => v.ToString("0", CultureInfo.InvariantCulture);
    }
}
