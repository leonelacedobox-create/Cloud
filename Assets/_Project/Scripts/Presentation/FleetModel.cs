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
        private readonly TextComposer _text = new TextComposer(256);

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

        /// <summary>Veces que el panel ha recompuesto sus textos (0.0.90): la puerta de refresco lo deja en su sitio si nada cambia.</summary>
        public int Compositions { get; private set; }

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

            // Puerta de refresco (0.0.90): la firma común de la logística.
            _gate.Begin(game);
            LogisticsSignature.Add(_gate, game.Context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            Compositions++;
            SimulationContext context = game.Context;
            // Al recomponer, los textos se componen en un búfer y conservan la cadena que dice lo mismo (0.0.90).
            TextComposer t = _text;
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
            t.Begin().Add("PARQUE MÓVIL: ").Add(state.Occupied).Add('/').Add(state.Capacity).Add(" PLAZAS · ").Add(state.Bays)
                .Add(state.Bays == 1 ? " NAVE DE PREPARACIÓN" : " NAVES DE PREPARACIÓN").Add(" · SURTIDOR ");
            StatusText = AddF0(t, state.PumpRate).Add(" L/MIN").Text(StatusText);
            double liters, capacity;
            state.TankTotals(out liters, out capacity);
            if (state.OwnFuel)
            {
                // Los litros enteros: el panel no recompone por cada fracción que quemen los grupos electrógenos.
                AddTanks(AddF0(t.Begin().Add("REPOSTAJE DEL DEPÓSITO DE BASE CENTRAL: "), economy.Base.View(state.FuelItem, Stockpile.Whole)).Add(" L DISPONIBLES · "), liters, capacity);
                if (state.DryAlerted) t.Add(" · SIN GASÓLEO PARA REPOSTAR");
            }
            else
            {
                AddTanks(t.Begin().Add("REPOSTAJE ABASTECIDO POR EL ALTO MANDO · "), liters, capacity);
            }

            FuelText = t.Text(FuelText);
            double payload;
            int slots;
            state.ReadyLift(out payload, out slots);
            FleetSystem.AddTonnes(t.Begin().Add("LISTOS ").Add(ready).Add('/').Add(state.Units.Count).Add(" · CAPACIDAD LISTA "), payload);
            LiftText = t.Add(" / ").Add(slots).Add(" POSICIONES").Text(LiftText);
            AddAttached(t.Begin(), context, state);
            AttachedText = t.Length > 0 ? t.Text(AttachedText) : string.Empty;
            t.Begin().Add("EN CAMPAÑA: ").Add(state.TotalAcquired).Add(state.TotalAcquired == 1 ? " ALTA · " : " ALTAS · ").Add(state.TotalDecommissioned)
                .Add(state.TotalDecommissioned == 1 ? " BAJA · " : " BAJAS · ");
            AddF0(AddF0(t, state.FuelDrawn).Add(" L DEL DEPÓSITO PROPIO · "), state.FuelSupplied);
            SummaryText = t.Add(" L DEL ALTO MANDO").Text(SummaryText);
        }

        /// <summary>"EN DEPÓSITOS 120/160 L".</summary>
        private static TextComposer AddTanks(TextComposer into, double liters, double capacity)
            => AddF0(AddF0(into.Add("EN DEPÓSITOS "), liters).Add('/'), capacity).Add(" L");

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
                TextComposer t = _text;
                row.StatusText = AddStatusOf(t.Begin(), u).Text(row.StatusText);
                AddF0(AddF0(t.Begin().Add("DEPÓSITO "), u.Fuel).Add('/'), u.TankLiters).Add(" L");
                if (!double.IsInfinity(u.RangeKm)) AddF0(t.Add(" · AUTONOMÍA "), u.RangeKm).Add(" KM");
                row.FuelText = t.Text(row.FuelText);
                AddF0(t.Begin(), u.Odometer).Add(" KM · ").Add(u.Trips).Add(u.Trips == 1 ? " SALIDA" : " SALIDAS").Add(" · CHASIS ");
                row.RecordText = FleetSystem.AddPercent(t, u.Condition).Text(row.RecordText);
                EscortProfile escort = u.Definition.Escort;
                row.Escort = escort != null;
                row.AmmoFill = u.AmmoFraction;
                row.AmmoLow = escort != null && u.AmmoFraction + 1e-9 < FleetState.ReadyAmmoFraction;
                if (escort != null)
                {
                    AddF0(t.Begin().Add("DOTACIÓN "), Math.Floor(u.Ammo + 1e-9)).Add('/').Add(u.Loadout).Add(' ').Add(state.Catalog.Items[escort.Ammo].Name)
                        .Add(" · POTENCIA DE FUEGO ").Add(escort.Firepower, "0.0");
                    row.AmmoText = t.Text(row.AmmoText);
                }
                else
                {
                    row.AmmoText = string.Empty;
                }

                row.CanDecommission = u.Status == FleetUnitStatus.InBase && !u.Stationed;
                row.Stationed = u.Stationed;
                row.HomeText = u.Stationed ? t.Begin().Add("DESTACADO EN ").Add(u.Home.Callsign).Text(row.HomeText) : "PARQUE DE BASE CENTRAL";
                // Lo que daba FleetState.Salvage(u).Describe, sin crear el lote escalado.
                double salvage = FleetState.SalvageFraction * Math.Max(0, Math.Min(1, u.Condition));
                row.SalvageText = u.Definition.Cost.AddDescribeScaled(t.Begin().Add("EL DESGUACE RECUPERA: "), state.Catalog.Items, salvage).Text(row.SalvageText);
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

        /// <summary>El mismo texto que <see cref="StatusOf"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.90).</summary>
        internal static TextComposer AddStatusOf(TextComposer into, FleetUnit u)
        {
            switch (u.Status)
            {
                case FleetUnitStatus.Assigned: return into.Add("EN SERVICIO: ").Add(u.Assignment);
                case FleetUnitStatus.Workshop: return into.Add("EN TALLER");
            }

            if (u.Unserviceable) return AddAt(into, u).Add(" · CHASIS FUERA DE SERVICIO");
            if (!u.Refueling && !u.Rearming) return u.Ready ? (u.Stationed ? into.Add("LISTO EN ").Add(u.Home.Callsign) : into.Add("LISTO")) : AddAt(into, u);
            if (u.Ready && u.Stationed) into.Add("LISTO EN ").Add(u.Home.Callsign).Add(" · ");
            else if (u.Ready) into.Add("LISTO · ");
            else if (u.Stationed) AddAt(into, u).Add(" · ");
            if (u.Refueling) FleetSystem.AddPercent(into.Add("REPOSTANDO "), u.FuelFraction);
            if (u.Rearming) ConvoyModel.AddAmmoOf(into.Add(u.Refueling ? " · " : string.Empty).Add("REMUNICIONANDO "), u);
            return into;
        }

        /// <summary>"EN DIN" o "EN BASE".</summary>
        private static TextComposer AddAt(TextComposer into, FleetUnit u) => u.Stationed ? into.Add("EN ").Add(u.Home.Callsign) : into.Add("EN BASE");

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
                TextComposer t = _text;
                row.SpecText = AddSpecOf(t.Begin(), v).Text(row.SpecText);
                row.CostText = FleetSystem.AddHours(v.Cost.AddDescribe(t.Begin(), state.Catalog.Items).Add(" · MONTAJE "), Math.Max(1, v.BuildHours * 60)).Text(row.CostText);
                int count = state.Count(v);
                int ordered = state.Ordered(v);
                t.Begin().Add("EN PARQUE ").Add(count);
                if (ordered > 0) t.Add(" · EN PREPARACIÓN ").Add(ordered);
                row.CountText = t.Text(row.CountText);
                row.Authorized = FleetSystem.Authorized(context, v);
                AddBlockOf(t.Begin(), state, economy, v, row.Authorized);
                row.BlockText = t.Length > 0 ? t.Text(row.BlockText) : string.Empty;
                row.CanOrder = row.BlockText.Length == 0;
            }
        }

        private static TextComposer AddBlockOf(TextComposer into, FleetState state, EconomyState economy, VehicleDefinition v, bool authorized)
        {
            if (!authorized)
            {
                UnlockDefinition unlock;
                return into.Add("REQUIERE AUTORIZACIÓN: ").Add(state.Catalog.Unlocks.TryGet(v.Unlock, out unlock) ? unlock.Name : v.Unlock);
            }

            if (state.FreeSlots <= 0) return into.Add("PARQUE COMPLETO (").Add(state.Occupied).Add('/').Add(state.Capacity).Add(" PLAZAS)");
            if (state.Queue.Count >= FleetState.MaxQueue) return into.Add("COLA DE ALTAS COMPLETA");
            if (!economy.Base.CanAfford(v.Cost)) return into.Add("MATERIAL INSUFICIENTE");
            return into;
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

        /// <summary>El mismo texto que <see cref="SpecOf"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.90).</summary>
        public static TextComposer AddSpecOf(TextComposer into, VehicleDefinition v)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            if (v.Cargo == CargoRestriction.None) into.Add("SIN CARGA");
            else if (v.Cargo == CargoRestriction.LiquidOnly) AddF0(into, v.PayloadKg).Add(" L DE CARGA LÍQUIDA");
            else FleetSystem.AddTonnes(into, v.PayloadKg).Add(" · ").Add(v.CargoSlots).Add(" POS");
            AddF0(AddF0(AddF0(into.Add(" · "), v.SpeedKmh).Add(" KM/H · "), v.FuelPer100Km).Add(" L/100 KM · DEPÓSITO "), v.TankLiters).Add(" L");
            if (v.Armor >= 0.1) FleetSystem.AddPercent(into.Add(" · BLINDAJE "), v.Armor);
            if (v.Airborne) into.Add(" · AÉREO");
            if (v.Escort != null) into.Add(" · POTENCIA DE FUEGO ").Add(v.Escort.Firepower, "0.0").Add(" · DOTACIÓN ").Add(v.Escort.Loadout).Add(" CAJAS");
            return into;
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
                TextComposer t = _text;
                // Lo que daba FleetState.Refund(q).Describe, sin crear el lote escalado.
                row.RefundText = q.Definition.Cost.AddDescribeScaled(t.Begin().Add("SE RECUPERA: "), state.Catalog.Items, 1 - q.Progress).Text(row.RefundText);
                int bay = 0;
                for (int b = 1; b < bays; b++)
                {
                    if (_bayFree[b] < _bayFree[bay]) bay = b;
                }

                double eta = _bayFree[bay] + q.Remaining;
                _bayFree[bay] = eta;
                if (row.InBay) FleetSystem.AddHours(FleetSystem.AddPercent(t.Begin().Add("NAVE ").Add(bay + 1).Add(" · "), q.Progress).Add(" · QUEDAN "), q.Remaining);
                else FleetSystem.AddHours(t.Begin().Add("EN ESPERA DE NAVE · ALTA ESTIMADA EN "), eta);
                row.Text = t.Text(row.Text);
            }
        }

        /// <summary>Los vehículos adscritos a servicios fijos autorizados (nada si no hay ninguno).</summary>
        private static TextComposer AddAttached(TextComposer into, SimulationContext context, FleetState state)
        {
            IUnlockQuery unlocks;
            context.Services.TryGet(out unlocks);
            int start = into.Length;
            foreach (MotorPoolDutyDefinition d in state.Catalog.MotorPool)
            {
                if (!string.IsNullOrEmpty(d.RequiredUnlock) && (unlocks == null || !unlocks.IsUnlocked(d.RequiredUnlock))) continue;
                into.Add(into.Length == start ? "ADSCRITOS A SERVICIOS FIJOS, FUERA DE LA FLOTA DE CONVOYES: " : ", ").Add(d.Name).Add(" (").Add(d.Vehicle.Name).Add(')');
            }

            return into;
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

        /// <summary>El mismo texto que <see cref="DashboardText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.90).</summary>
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

        private static TextComposer AddF0(TextComposer into, double v) => into.Add(v, "0");
    }
}
