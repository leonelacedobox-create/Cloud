using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Logistics.Fleet
{
    /// <summary>Situación de una unidad del parque móvil.</summary>
    public enum FleetUnitStatus
    {
        /// <summary>En el parque de Base Central: repostando o lista para salir.</summary>
        InBase = 0,

        /// <summary>Asignada a una misión (convoy, puente aéreo): fuera del parque.</summary>
        Assigned = 1,

        /// <summary>En el taller del parque: reparación de chasis o revisión periódica (0.0.35).</summary>
        Workshop = 2,
    }

    /// <summary>Vehículo dado de alta en el parque móvil, con indicativo propio.</summary>
    public sealed class FleetUnit
    {
        internal FleetUnit(int serial, VehicleDefinition definition, int number)
        {
            Serial = serial;
            Definition = definition;
            Number = number;
            Callsign = FleetState.CallsignOf(definition, number);
        }

        /// <summary>Número de registro único en la campaña (no se reutiliza).</summary>
        public int Serial { get; }

        public VehicleDefinition Definition { get; }

        /// <summary>Número de la unidad dentro de su tipo.</summary>
        public int Number { get; }

        /// <summary>"TTE-02".</summary>
        public string Callsign { get; }

        public FleetUnitStatus Status { get; internal set; }

        /// <summary>Etiqueta de la misión asignada (vacía en el parque).</summary>
        public string Assignment { get; internal set; } = string.Empty;

        /// <summary>Kilómetros recorridos desde el alta.</summary>
        public double Odometer { get; internal set; }

        /// <summary>Estado del chasis [0, 1]: lo merma el desgaste por kilómetro.</summary>
        public double Condition { get; internal set; } = 1;

        /// <summary>Cuentakilómetros en la última revisión periódica (0 desde el alta; 0.0.35).</summary>
        public double ServiceOdometer { get; internal set; }

        /// <summary>Kilómetros recorridos desde la última revisión.</summary>
        public double SinceService => Math.Max(0, Odometer - ServiceOdometer);

        /// <summary>Fracción del intervalo de revisión consumida (0 si el tipo no se revisa).</summary>
        public double ServiceFraction => Definition.ServiceKm <= 0 ? 0 : SinceService / Definition.ServiceKm;

        /// <summary>Ha superado el intervalo de revisión del tipo: desgaste y averías aumentan.</summary>
        public bool ServiceOverdue => Definition.ServiceKm > 0 && SinceService + 1e-9 >= Definition.ServiceKm;

        /// <summary>Factor de velocidad por desgaste: −25 % con el chasis a cero (0.0.35).</summary>
        public double SpeedFactor => 1 - FleetState.WornSpeedLoss * (1 - Math.Max(0, Math.Min(1, Condition)));

        /// <summary>Factor de consumo por desgaste: +30 % con el chasis a cero (0.0.35).</summary>
        public double FuelFactor => 1 + FleetState.WornFuelGain * (1 - Math.Max(0, Math.Min(1, Condition)));

        /// <summary>Factor de probabilidad de avería en ruta: ×1.5 fuera de revisión (0.0.35).</summary>
        public double BreakdownFactor => ServiceOverdue ? FleetState.OverdueBreakdownFactor : 1;

        /// <summary>Velocidad de marcha del tipo con el desgaste del chasis.</summary>
        public double SpeedKmh => Definition.SpeedKmh * SpeedFactor;

        /// <summary>Litros en el depósito.</summary>
        public double Fuel { get; internal set; }

        /// <summary>Salidas completadas.</summary>
        public int Trips { get; internal set; }

        /// <summary>Minuto de parque del alta.</summary>
        public long Since { get; internal set; }

        /// <summary>
        /// Depósito avanzado donde está destacada (0.0.32): null en el parque de Base Central. Una
        /// unidad destacada sale, repone combustible y dotación y vuelve a su depósito.
        /// </summary>
        public RouteNodeDefinition Home { get; internal set; }

        /// <summary>Destacada en un depósito avanzado.</summary>
        public bool Stationed => Home != null;

        /// <summary>
        /// Tiene su parque en el nodo: Base Central (null o nodo de tipo base) si no está destacada,
        /// o el depósito avanzado donde lo está.
        /// </summary>
        public bool StationedAt(RouteNodeDefinition node) => node == null || node.Kind == RouteNodeKind.Base ? Home == null : Home == node;

        /// <summary>Cajas de munición a bordo de la dotación de escolta (0.0.31; 0 sin armamento).</summary>
        public double Ammo { get; internal set; }

        /// <summary>Cajas de la dotación completa (0 si el tipo no escolta).</summary>
        public int Loadout => Definition.Escort != null ? Definition.Escort.Loadout : 0;

        /// <summary>Fracción de la dotación a bordo (1 si el tipo no escolta).</summary>
        public double AmmoFraction => Loadout <= 0 ? 1 : Math.Max(0, Math.Min(1, Ammo / Loadout));

        /// <summary>Cajas que faltan para completar la dotación.</summary>
        public double AmmoDeficit => Math.Max(0, Loadout - Ammo);

        /// <summary>Con armamento de escolta y al menos una caja a bordo.</summary>
        public bool Armed => Definition.Escort != null && Ammo + 1e-9 >= 1;

        public double TankLiters => Definition.TankLiters;

        public double FuelFraction => TankLiters <= 0 ? 1 : Math.Max(0, Math.Min(1, Fuel / TankLiters));

        /// <summary>Litros que faltan para llenar el depósito.</summary>
        public double FuelDeficit => Math.Max(0, TankLiters - Fuel);

        /// <summary>Kilómetros que puede recorrer con el depósito actual y el consumo de su desgaste.</summary>
        public double RangeKm => Definition.FuelPer100Km <= 0 ? double.PositiveInfinity : Fuel / (Definition.FuelPer100Km * FuelFactor) * 100;

        /// <summary>Chasis por debajo del mínimo de servicio: no sale hasta pasar por el taller.</summary>
        public bool Unserviceable => Condition < FleetState.MinCondition;

        /// <summary>
        /// En el parque, con el depósito por encima del umbral de salida y el chasis en servicio. Un
        /// vehículo de escolta sin carga exige además la mitad de su dotación de munición (0.0.31).
        /// </summary>
        public bool Ready => Status == FleetUnitStatus.InBase && !Unserviceable && FuelFraction + 1e-9 >= FleetState.ReadyFuelFraction
            && (!Definition.EscortOnly || AmmoFraction + 1e-9 >= FleetState.ReadyAmmoFraction);

        /// <summary>En el parque con la dotación de escolta incompleta.</summary>
        public bool Rearming => Status == FleetUnitStatus.InBase && AmmoDeficit >= 1 - 1e-9;

        /// <summary>En el parque con el depósito incompleto.</summary>
        public bool Refueling => Status == FleetUnitStatus.InBase && FuelDeficit > 1e-6;
    }

    /// <summary>Alta de vehículo pagada y en espera o en montaje en una nave de preparación.</summary>
    public sealed class FleetOrder
    {
        internal FleetOrder(int ticket, VehicleDefinition definition, double minutes)
        {
            Ticket = ticket;
            Definition = definition;
            TotalMinutes = minutes;
            Remaining = minutes;
        }

        /// <summary>Número de la orden de alta (único en la campaña).</summary>
        public int Ticket { get; }

        public VehicleDefinition Definition { get; }

        public double TotalMinutes { get; internal set; }

        /// <summary>Minutos de montaje pendientes.</summary>
        public double Remaining { get; internal set; }

        /// <summary>Ocupa una nave de preparación en este minuto.</summary>
        public bool InBay { get; internal set; }

        /// <summary>Esperó nave libre (se avisa al empezar su montaje).</summary>
        public bool Waited { get; internal set; }

        public double Progress => TotalMinutes <= 0 ? 1 : Math.Max(0, Math.Min(1, 1 - Remaining / TotalMinutes));

        /// <summary>El montaje ya consumió parte del material.</summary>
        public bool Started => Remaining < TotalMinutes - 1e-9;
    }

    /// <summary>
    /// Parque móvil de Base Central (0.0.27): vehículos dados de alta con indicativo, cuentakilómetros,
    /// estado de chasis y depósito; cola de altas que se montan en naves de preparación; plazas del
    /// parque; surtidor de repostaje. Las asignaciones a misiones (convoyes desde 0.0.28) reservan y
    /// liberan unidades a través de <see cref="TryAssign"/> y <see cref="Release"/>.
    /// </summary>
    public sealed class FleetState : ISaveParticipant, IStateHashContributor, IIntegrityParticipant
    {
        /// <summary>Autorización que constituye el parque móvil (con el centro de control de rutas).</summary>
        public const string Unlock = "unl.routes";

        /// <summary>
        /// Autorización a partir de la cual el parque reposta del depósito propio de Base Central
        /// (antes, el Alto Mando abastece al parque: 0.0.22).
        /// </summary>
        public const string OwnFuelUnlock = "unl.lines.diesel";

        public const string Callsign = "JEFE DEL PARQUE MÓVIL";

        /// <summary>Plazas del parque sin ampliaciones.</summary>
        public const double BaseCapacity = 6;

        /// <summary>Plazas máximas del parque.</summary>
        public const int MaxCapacity = 24;

        /// <summary>Orden de repostaje: el depósito más bajo primero y, a igualdad, el número de unidad.</summary>
        public static int RefuelCompare(FleetUnit a, FleetUnit b)
        {
            int c = a.FuelFraction.CompareTo(b.FuelFraction);
            return c != 0 ? c : a.Serial.CompareTo(b.Serial);
        }

        /// <summary>
        /// Ordena una cola de repostaje por <see cref="RefuelCompare"/> (0.0.96). El número de unidad es
        /// único, así que el orden es total y la inserción da el mismo orden que <c>List.Sort</c>, sin el
        /// comparador envuelto que <c>Sort</c> crea en cada llamada.
        /// </summary>
        public static void SortForRefuel(List<FleetUnit> units)
        {
            for (int i = 1; i < units.Count; i++)
            {
                FleetUnit u = units[i];
                int j = i - 1;
                while (j >= 0 && RefuelCompare(units[j], u) > 0)
                {
                    units[j + 1] = units[j];
                    j--;
                }

                units[j + 1] = u;
            }
        }

        /// <summary>Naves de preparación sin ampliaciones.</summary>
        public const double BaseBays = 1;

        public const int MaxBays = 4;

        /// <summary>Caudal del surtidor sin ampliaciones (litros por minuto de campaña).</summary>
        public const double BasePumpRate = 20;

        /// <summary>Altas en cola como máximo (en naves y en espera).</summary>
        public const int MaxQueue = 6;

        /// <summary>Fracción de depósito con la que una unidad se considera lista para salir.</summary>
        public const double ReadyFuelFraction = 0.5;

        /// <summary>Estado de chasis por debajo del cual la unidad no sale.</summary>
        public const double MinCondition = 0.25;

        /// <summary>Fracción de la dotación de munición con la que sale un vehículo de escolta (0.0.31).</summary>
        public const double ReadyAmmoFraction = 0.5;

        /// <summary>Cajas por minuto que embarca cada vehículo de escolta en el parque.</summary>
        public const double RearmBoxesPerMinute = 2;

        /// <summary>Fracción del coste que recupera el desguace de una unidad con el chasis intacto.</summary>
        public const double SalvageFraction = 0.5;

        /// <summary>Pérdida de velocidad con el chasis a cero: lineal con el desgaste (0.0.35).</summary>
        public const double WornSpeedLoss = 0.25;

        /// <summary>Aumento de consumo con el chasis a cero: lineal con el desgaste (0.0.35).</summary>
        public const double WornFuelGain = 0.3;

        /// <summary>Desgaste por kilómetro de una unidad fuera de revisión (0.0.35).</summary>
        public const double OverdueWearFactor = 1.5;

        /// <summary>Probabilidad de avería en ruta de una unidad fuera de revisión (0.0.35).</summary>
        public const double OverdueBreakdownFactor = 1.5;

        /// <summary>Intervalo del parte de flota (6 h de campaña).</summary>
        public const int ReportMinutes = 360;

        private readonly List<FleetUnit> _units = new List<FleetUnit>();
        private readonly List<FleetOrder> _queue = new List<FleetOrder>();
        private readonly int[] _numbers;

        public FleetState(GameCatalog catalog)
        {
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _numbers = new int[catalog.Vehicles.Count];
            ItemId fuel;
            HasFuelItem = catalog.Items.TryGet(ItemKeys.Fuel, out fuel);
            FuelItem = fuel;
        }

        public GameCatalog Catalog { get; }

        /// <summary>Hay vehículos en el catálogo.</summary>
        public bool HasFleet => Catalog.Vehicles.Count > 0;

        public bool HasFuelItem { get; }

        public ItemId FuelItem { get; }

        /// <summary>Unidades en servicio por número de registro.</summary>
        public IReadOnlyList<FleetUnit> Units => _units;

        public string IntegrityKey => "log.fleet";

        private readonly HashSet<int> _inspected = new HashSet<int>();

        /// <summary>
        /// Inspección (0.0.89): depósito entre cero y la capacidad del tanque, estado entre 0 y 1, cuentakilómetros y munición
        /// de escolta dentro de su dotación, números de serie únicos y acumulados de gasóleo no negativos.
        /// </summary>
        public void Inspect(IntegrityInspection inspection)
        {
            _inspected.Clear();
            for (int i = 0; i < _units.Count; i++)
            {
                FleetUnit u = _units[i];
                string what = u.Callsign;
                inspection.That(new IntegrityLabel(what, "SERIE", u.Serial), _inspected.Add(u.Serial), "NÚMERO DE SERIE DUPLICADO");
                inspection.Within(new IntegrityLabel(what, "DEPÓSITO"), u.Fuel, 0, Math.Max(0, u.Definition.TankLiters));
                inspection.Within(new IntegrityLabel(what, "ESTADO"), u.Condition, 0, 1);
                inspection.NonNegative(new IntegrityLabel(what, "CUENTAKILÓMETROS"), u.Odometer);
                inspection.Within(new IntegrityLabel(what, "REVISIÓN"), u.ServiceOdometer, 0, u.Odometer);
                inspection.Within(new IntegrityLabel(what, "MUNICIÓN"), u.Ammo, 0, Math.Max(0, u.Loadout));
            }

            inspection.NonNegative("GASÓLEO SURTIDO", FuelDrawn);
            inspection.NonNegative("GASÓLEO RECIBIDO", FuelSupplied);
            inspection.NonNegative("MUNICIÓN CARGADA", AmmoLoaded);
        }

        /// <summary>Altas en orden de llegada.</summary>
        public IReadOnlyList<FleetOrder> Queue => _queue;

        /// <summary>Minutos de parque transcurridos desde que se constituyó.</summary>
        public long Minute { get; internal set; }

        /// <summary>Ya se recibió la dotación inicial.</summary>
        public bool Issued { get; internal set; }

        /// <summary>Primera cisterna entregada por el Alto Mando con el gasóleo propio (o ya había una, 0.0.40).</summary>
        public bool TankerIssued { get; internal set; }

        /// <summary>Plazas vigentes del parque.</summary>
        public int Capacity { get; internal set; } = (int)BaseCapacity;

        /// <summary>Naves de preparación vigentes.</summary>
        public int Bays { get; internal set; } = (int)BaseBays;

        /// <summary>Caudal vigente del surtidor (L/min).</summary>
        public double PumpRate { get; internal set; } = BasePumpRate;

        /// <summary>El parque reposta del depósito propio (si no, lo abastece el Alto Mando).</summary>
        public bool OwnFuel { get; internal set; }

        /// <summary>Aviso de depósito de Base Central sin gasóleo para repostar ya emitido.</summary>
        public bool DryAlerted { get; internal set; }

        /// <summary>Litros repostados en el minuto en curso (derivado; no se guarda).</summary>
        public double LastPumped { get; internal set; }

        /// <summary>Litros que faltaron en el minuto en curso por depósito vacío (derivado).</summary>
        public double LastShort { get; internal set; }

        public int NextSerial { get; internal set; } = 1;

        public int NextTicket { get; internal set; } = 1;

        public int TotalAcquired { get; internal set; }

        public int TotalDecommissioned { get; internal set; }

        /// <summary>Litros repostados del depósito propio desde que se constituyó el parque.</summary>
        public double FuelDrawn { get; internal set; }

        /// <summary>Litros abastecidos por el Alto Mando.</summary>
        public double FuelSupplied { get; internal set; }

        /// <summary>Cajas de munición embarcadas en las dotaciones de escolta desde Base Central (0.0.31).</summary>
        public double AmmoLoaded { get; internal set; }

        /// <summary>Aviso emitido: faltan cajas en Base Central para completar las dotaciones de escolta.</summary>
        public bool AmmoAlerted { get; internal set; }

        public double PeriodFuel { get; internal set; }

        public int PeriodAcquired { get; internal set; }

        /// <summary>Se incrementa con cada cambio estructural (altas, bajas, asignaciones, órdenes).</summary>
        public int Revision { get; private set; }

        internal void Touch() => Revision++;

        public static string CallsignOf(VehicleDefinition definition, int number) => definition.Code + "-" + (number < 10 ? "0" : string.Empty) + number;

        /// <summary>Plazas ocupadas: unidades en servicio y altas en cola.</summary>
        public int Occupied => _units.Count + _queue.Count;

        public int FreeSlots => Math.Max(0, Capacity - Occupied);

        public FleetUnit Unit(int serial)
        {
            for (int i = 0; i < _units.Count; i++)
            {
                if (_units[i].Serial == serial) return _units[i];
            }

            return null;
        }

        public FleetUnit Find(string callsign)
        {
            if (string.IsNullOrEmpty(callsign)) return null;
            for (int i = 0; i < _units.Count; i++)
            {
                if (string.Equals(_units[i].Callsign, callsign, StringComparison.Ordinal)) return _units[i];
            }

            return null;
        }

        public FleetOrder Order(int ticket)
        {
            for (int i = 0; i < _queue.Count; i++)
            {
                if (_queue[i].Ticket == ticket) return _queue[i];
            }

            return null;
        }

        /// <summary>Unidades del tipo en servicio.</summary>
        public int Count(VehicleDefinition definition)
        {
            int n = 0;
            for (int i = 0; i < _units.Count; i++)
            {
                if (_units[i].Definition == definition) n++;
            }

            return n;
        }

        public int Count(FleetUnitStatus status)
        {
            int n = 0;
            for (int i = 0; i < _units.Count; i++)
            {
                if (_units[i].Status == status) n++;
            }

            return n;
        }

        public int ReadyCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _units.Count; i++)
                {
                    if (_units[i].Ready) n++;
                }

                return n;
            }
        }

        /// <summary>Altas del tipo en cola.</summary>
        public int Ordered(VehicleDefinition definition)
        {
            int n = 0;
            for (int i = 0; i < _queue.Count; i++)
            {
                if (_queue[i].Definition == definition) n++;
            }

            return n;
        }

        /// <summary>
        /// Unidad lista del tipo con más combustible y mejor chasis (desempate por registro): la
        /// que el parque entrega a una misión. Null si no hay ninguna.
        /// </summary>
        public FleetUnit Available(VehicleDefinition definition)
        {
            FleetUnit best = null;
            for (int i = 0; i < _units.Count; i++)
            {
                FleetUnit u = _units[i];
                if (u.Definition != definition || !u.Ready) continue;
                if (best == null || u.FuelFraction > best.FuelFraction + 1e-9
                    || (Math.Abs(u.FuelFraction - best.FuelFraction) <= 1e-9 && u.Condition > best.Condition + 1e-9))
                {
                    best = u;
                }
            }

            return best;
        }

        /// <summary>Unidades con su parque en el nodo (Base Central con null), en servicio o no.</summary>
        public int StationedCount(RouteNodeDefinition node)
        {
            int n = 0;
            for (int i = 0; i < _units.Count; i++)
            {
                if (_units[i].StationedAt(node)) n++;
            }

            return n;
        }

        /// <summary>Unidades destacadas en depósitos avanzados.</summary>
        public int StationedTotal
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _units.Count; i++)
                {
                    if (_units[i].Stationed) n++;
                }

                return n;
            }
        }

        /// <summary>Cambia el parque de la unidad (0.0.32): un depósito avanzado o Base Central (null o nodo base).</summary>
        internal void Station(FleetUnit unit, RouteNodeDefinition node)
        {
            if (unit == null) return;
            RouteNodeDefinition home = node == null || node.Kind == RouteNodeKind.Base ? null : node;
            if (unit.Home == home) return;
            unit.Home = home;
            Touch();
        }

        /// <summary>Carga útil (kg) y posiciones de las unidades terrestres listas.</summary>
        public void ReadyLift(out double payloadKg, out int slots)
        {
            payloadKg = 0;
            slots = 0;
            for (int i = 0; i < _units.Count; i++)
            {
                FleetUnit u = _units[i];
                if (!u.Ready || u.Definition.Airborne || u.Definition.Cargo != CargoRestriction.General) continue;
                payloadKg += u.Definition.PayloadKg;
                slots += u.Definition.CargoSlots;
            }
        }

        /// <summary>Litros en los depósitos de las unidades y su capacidad total.</summary>
        public void TankTotals(out double liters, out double capacity)
        {
            liters = 0;
            capacity = 0;
            for (int i = 0; i < _units.Count; i++)
            {
                liters += _units[i].Fuel;
                capacity += _units[i].TankLiters;
            }
        }

        /// <summary>
        /// Reserva la unidad para una misión: deja el parque y no reposta hasta su regreso. Falso si
        /// no está lista.
        /// </summary>
        public bool TryAssign(FleetUnit unit, string assignment)
        {
            if (unit == null || !_units.Contains(unit) || !unit.Ready) return false;
            unit.Status = FleetUnitStatus.Assigned;
            unit.Assignment = string.IsNullOrEmpty(assignment) ? "SERVICIO" : assignment;
            Touch();
            return true;
        }

        /// <summary>
        /// Consume combustible de una unidad asignada (litros). Devuelve los litros que realmente
        /// había en el depósito.
        /// </summary>
        public double Burn(FleetUnit unit, double liters)
        {
            if (unit == null || liters <= 0 || double.IsNaN(liters)) return 0;
            double used = Math.Min(unit.Fuel, liters);
            unit.Fuel -= used;
            return used;
        }

        /// <summary>
        /// Anota kilómetros recorridos: cuentakilómetros y desgaste de chasis (desgaste por 100 km del
        /// tipo × <paramref name="wearFactor"/>, p. ej. el factor de firme de la vía).
        /// </summary>
        public void Drive(FleetUnit unit, double km, double wearFactor)
        {
            if (unit == null || km <= 0 || double.IsNaN(km) || double.IsInfinity(km)) return;
            double wear = unit.Definition.WearPer100Km * km / 100 * Math.Max(0, wearFactor) * (unit.ServiceOverdue ? OverdueWearFactor : 1);
            unit.Odometer += km;
            unit.Condition = Math.Max(0, unit.Condition - wear);
        }

        /// <summary>
        /// Daño de chasis por contacto o avería grave en ruta (0.0.30). Devuelve la condición
        /// perdida realmente.
        /// </summary>
        internal double Damage(FleetUnit unit, double amount)
        {
            if (unit == null || !(amount > 0) || double.IsInfinity(amount)) return 0;
            double before = unit.Condition;
            unit.Condition = Math.Max(0, unit.Condition - amount);
            Touch();
            return before - unit.Condition;
        }

        /// <summary>Gasta cajas de la dotación de escolta (0.0.31). Devuelve las cajas gastadas realmente.</summary>
        internal double Expend(FleetUnit unit, double boxes)
        {
            if (unit == null || !(boxes > 0) || double.IsInfinity(boxes)) return 0;
            double used = Math.Min(unit.Ammo, boxes);
            unit.Ammo -= used;
            if (used > 0) Touch();
            return used;
        }

        /// <summary>Devuelve la unidad al parque al terminar su misión.</summary>
        public bool Release(FleetUnit unit, bool completed)
        {
            if (unit == null || !_units.Contains(unit) || unit.Status != FleetUnitStatus.Assigned) return false;
            unit.Status = FleetUnitStatus.InBase;
            unit.Assignment = string.Empty;
            if (completed) unit.Trips++;
            Touch();
            return true;
        }

        /// <summary>Pasa al taller una unidad del parque de Base Central (0.0.35).</summary>
        internal bool EnterWorkshop(FleetUnit unit)
        {
            if (unit == null || !_units.Contains(unit) || unit.Status != FleetUnitStatus.InBase || unit.Stationed) return false;
            unit.Status = FleetUnitStatus.Workshop;
            unit.Assignment = string.Empty;
            Touch();
            return true;
        }

        /// <summary>Devuelve al parque una unidad del taller (0.0.35).</summary>
        internal bool LeaveWorkshop(FleetUnit unit)
        {
            if (unit == null || !_units.Contains(unit) || unit.Status != FleetUnitStatus.Workshop) return false;
            unit.Status = FleetUnitStatus.InBase;
            Touch();
            return true;
        }

        /// <summary>Repara el chasis hasta la condición indicada. Devuelve la condición recuperada.</summary>
        internal double Restore(FleetUnit unit, double condition)
        {
            if (unit == null || double.IsNaN(condition)) return 0;
            double target = Math.Max(0, Math.Min(1, condition));
            if (target <= unit.Condition) return 0;
            double gained = target - unit.Condition;
            unit.Condition = target;
            Touch();
            return gained;
        }

        /// <summary>Anota la revisión periódica: el intervalo vuelve a contar desde el cuentakilómetros actual.</summary>
        internal void Serviced(FleetUnit unit)
        {
            if (unit == null) return;
            unit.ServiceOdometer = unit.Odometer;
            Touch();
        }

        /// <summary>Retira la unidad del parque (pérdida en misión o baja). Falso si no estaba.</summary>
        public bool Remove(FleetUnit unit)
        {
            if (unit == null || !_units.Remove(unit)) return false;
            Touch();
            return true;
        }

        internal FleetUnit Commission(VehicleDefinition definition, double fuel, bool acquired)
        {
            int index = Catalog.Vehicles.IndexOf(definition.Id);
            int number = ++_numbers[index];
            var unit = new FleetUnit(NextSerial++, definition, number)
            {
                Fuel = Math.Max(0, Math.Min(definition.TankLiters, fuel)),
                Since = Minute,
            };
            _units.Add(unit);
            if (acquired)
            {
                TotalAcquired++;
                PeriodAcquired++;
            }

            Touch();
            return unit;
        }

        internal FleetOrder Enqueue(VehicleDefinition definition)
        {
            var order = new FleetOrder(NextTicket++, definition, Math.Max(1, definition.BuildHours * 60));
            _queue.Add(order);
            Touch();
            return order;
        }

        internal bool Dequeue(FleetOrder order)
        {
            if (!_queue.Remove(order)) return false;
            Touch();
            return true;
        }

        /// <summary>Número de la última unidad dada de alta de un tipo (0 si ninguna).</summary>
        public int LastNumber(VehicleDefinition definition)
        {
            int index = Catalog.Vehicles.IndexOf(definition.Id);
            return index < 0 ? 0 : _numbers[index];
        }

        /// <summary>Material que recupera el desguace de la unidad: mitad del coste por el estado del chasis.</summary>
        public static ItemBundle Salvage(FleetUnit unit) => unit.Definition.Cost.Scale(SalvageFraction * Math.Max(0, Math.Min(1, unit.Condition)));

        /// <summary>Material que se devuelve al cancelar un alta: lo no montado todavía.</summary>
        public static ItemBundle Refund(FleetOrder order) => order.Definition.Cost.Scale(1 - order.Progress);

        public string SaveKey => "log.fleet";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("minute", Minute);
            root.Set("issued", Issued);
            root.Set("tankerIssued", TankerIssued);
            root.Set("capacity", Capacity);
            root.Set("bays", Bays);
            root.Set("pump", PumpRate);
            root.Set("ownFuel", OwnFuel);
            root.Set("dry", DryAlerted);
            root.Set("nextSerial", NextSerial);
            root.Set("nextTicket", NextTicket);
            root.Set("acquired", TotalAcquired);
            root.Set("decommissioned", TotalDecommissioned);
            root.Set("drawn", FuelDrawn);
            root.Set("supplied", FuelSupplied);
            root.Set("ammoLoaded", AmmoLoaded);
            root.Set("ammoAlert", AmmoAlerted);
            root.Set("periodFuel", PeriodFuel);
            root.Set("periodAcquired", PeriodAcquired);
            var numbers = new JsonObject();
            for (int i = 0; i < _numbers.Length; i++)
            {
                if (_numbers[i] > 0) numbers.Set(Catalog.Vehicles[i].Id, _numbers[i]);
            }

            root.Set("numbers", numbers);
            var units = new JsonArray();
            for (int i = 0; i < _units.Count; i++)
            {
                FleetUnit u = _units[i];
                var o = new JsonObject();
                o.Set("serial", u.Serial);
                o.Set("type", u.Definition.Id);
                o.Set("number", u.Number);
                o.Set("status", (int)u.Status);
                o.Set("assignment", u.Assignment);
                o.Set("odometer", u.Odometer);
                o.Set("condition", u.Condition);
                if (u.ServiceOdometer > 0) o.Set("serviceOdo", u.ServiceOdometer);
                o.Set("fuel", u.Fuel);
                o.Set("trips", u.Trips);
                o.Set("since", u.Since);
                if (u.Definition.Escort != null) o.Set("ammo", u.Ammo);
                if (u.Home != null) o.Set("home", u.Home.Id);
                units.Add(o);
            }

            root.Set("units", units);
            var queue = new JsonArray();
            for (int i = 0; i < _queue.Count; i++)
            {
                FleetOrder q = _queue[i];
                var o = new JsonObject();
                o.Set("ticket", q.Ticket);
                o.Set("type", q.Definition.Id);
                o.Set("total", q.TotalMinutes);
                o.Set("remaining", q.Remaining);
                o.Set("inBay", q.InBay);
                o.Set("waited", q.Waited);
                queue.Add(o);
            }

            root.Set("queue", queue);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            Minute = Math.Max(0, state.GetLong("minute", 0));
            Issued = state.GetBool("issued", false);
            TankerIssued = state.GetBool("tankerIssued", false);
            Capacity = Math.Max(1, Math.Min(MaxCapacity, state.GetInt("capacity", (int)BaseCapacity)));
            Bays = Math.Max(1, Math.Min(MaxBays, state.GetInt("bays", (int)BaseBays)));
            PumpRate = Math.Max(0, Finite(state.GetDouble("pump", BasePumpRate), BasePumpRate));
            OwnFuel = state.GetBool("ownFuel", false);
            DryAlerted = state.GetBool("dry", false);
            TotalAcquired = Math.Max(0, state.GetInt("acquired", 0));
            TotalDecommissioned = Math.Max(0, state.GetInt("decommissioned", 0));
            FuelDrawn = Math.Max(0, Finite(state.GetDouble("drawn", 0), 0));
            FuelSupplied = Math.Max(0, Finite(state.GetDouble("supplied", 0), 0));
            AmmoLoaded = Math.Max(0, Finite(state.GetDouble("ammoLoaded", 0), 0));
            AmmoAlerted = state.GetBool("ammoAlert", false);
            PeriodFuel = Math.Max(0, Finite(state.GetDouble("periodFuel", 0), 0));
            PeriodAcquired = Math.Max(0, state.GetInt("periodAcquired", 0));
            Array.Clear(_numbers, 0, _numbers.Length);
            if (state.Has("numbers"))
            {
                JsonObject numbers = state.GetObject("numbers");
                for (int i = 0; i < _numbers.Length; i++) _numbers[i] = Math.Max(0, Math.Min(999, numbers.GetInt(Catalog.Vehicles[i].Id, 0)));
            }
            _units.Clear();
            _queue.Clear();
            int maxSerial = 0;
            JsonArray units = state.GetArray("units", true);
            for (int i = 0; i < units.Count; i++)
            {
                JsonObject o = units[i].AsObject();
                VehicleDefinition def;
                string type = o.GetString("type", string.Empty);
                if (!Catalog.Vehicles.TryGet(type, out def))
                {
                    context.Warn("VEHÍCULO DE TIPO RETIRADO DEL CATÁLOGO DESCARTADO: " + type);
                    continue;
                }

                int serial = Math.Max(1, o.GetInt("serial", 0));
                if (Unit(serial) != null)
                {
                    context.Warn("REGISTRO DE VEHÍCULO DUPLICADO DESCARTADO: " + serial);
                    continue;
                }

                int index = Catalog.Vehicles.IndexOf(def.Id);
                int number = Math.Max(1, Math.Min(999, o.GetInt("number", 1)));
                _numbers[index] = Math.Max(_numbers[index], number);
                int status = o.GetInt("status", 0);
                var unit = new FleetUnit(serial, def, number)
                {
                    Status = status >= 0 && status <= (int)FleetUnitStatus.Workshop ? (FleetUnitStatus)status : FleetUnitStatus.InBase,
                    Odometer = Math.Max(0, Finite(o.GetDouble("odometer", 0), 0)),
                    Condition = Math.Max(0, Math.Min(1, Finite(o.GetDouble("condition", 1), 1))),
                    ServiceOdometer = Math.Max(0, Finite(o.GetDouble("serviceOdo", 0), 0)),
                    Fuel = Math.Max(0, Math.Min(def.TankLiters, Finite(o.GetDouble("fuel", 0), 0))),
                    Trips = Math.Max(0, o.GetInt("trips", 0)),
                    Since = Math.Max(0, Math.Min(Minute, o.GetLong("since", 0))),
                };
                unit.ServiceOdometer = Math.Min(unit.ServiceOdometer, unit.Odometer);
                unit.Ammo = def.Escort != null ? Math.Max(0, Math.Min(def.Escort.Loadout, Finite(o.GetDouble("ammo", 0), 0))) : 0;
                unit.Assignment = unit.Status == FleetUnitStatus.Assigned ? o.GetString("assignment", "SERVICIO") : string.Empty;
                if (unit.Status == FleetUnitStatus.Assigned && string.IsNullOrEmpty(unit.Assignment)) unit.Assignment = "SERVICIO";
                string home = o.GetString("home", string.Empty);
                if (home.Length > 0)
                {
                    RouteNodeDefinition node;
                    if (Catalog.RouteNodes.TryGet(home, out node) && node.Kind == RouteNodeKind.Depot && Catalog.DepotAt(node) != null) unit.Home = node;
                    else context.Warn("UNIDAD " + unit.Callsign + " DESTACADA EN UN DEPÓSITO RETIRADO DEL MAPA: VUELVE A BASE CENTRAL");
                }

                maxSerial = Math.Max(maxSerial, serial);
                _units.Add(unit);
            }

            _units.Sort((a, b) => a.Serial.CompareTo(b.Serial));
            int maxTicket = 0;
            JsonArray queue = state.GetArray("queue", true);
            for (int i = 0; i < queue.Count && _queue.Count < MaxQueue; i++)
            {
                JsonObject o = queue[i].AsObject();
                VehicleDefinition def;
                string type = o.GetString("type", string.Empty);
                if (!Catalog.Vehicles.TryGet(type, out def))
                {
                    context.Warn("ALTA DE TIPO RETIRADO DEL CATÁLOGO DESCARTADA: " + type);
                    continue;
                }

                double total = Math.Max(1, Finite(o.GetDouble("total", def.BuildHours * 60), def.BuildHours * 60));
                int ticket = Math.Max(1, o.GetInt("ticket", 0));
                var order = new FleetOrder(ticket, def, total)
                {
                    Remaining = Math.Max(1e-6, Math.Min(total, Finite(o.GetDouble("remaining", total), total))),
                    InBay = o.GetBool("inBay", false),
                    Waited = o.GetBool("waited", false),
                };
                maxTicket = Math.Max(maxTicket, ticket);
                _queue.Add(order);
            }

            NextSerial = Math.Max(maxSerial + 1, Math.Max(1, state.GetInt("nextSerial", 1)));
            NextTicket = Math.Max(maxTicket + 1, Math.Max(1, state.GetInt("nextTicket", 1)));
            LastPumped = 0;
            LastShort = 0;
            Revision++;
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Minute).Add(Issued).Add(TankerIssued).Add(Capacity).Add(Bays).Add(PumpRate).Add(OwnFuel).Add(DryAlerted)
                .Add(NextSerial).Add(NextTicket).Add(TotalAcquired).Add(TotalDecommissioned).Add(FuelDrawn).Add(FuelSupplied)
                .Add(PeriodFuel).Add(PeriodAcquired).Add(_numbers.Length).Add(_units.Count).Add(_queue.Count).Add(AmmoLoaded).Add(AmmoAlerted);
            for (int i = 0; i < _numbers.Length; i++) hasher.Add(_numbers[i]);
            for (int i = 0; i < _units.Count; i++)
            {
                FleetUnit u = _units[i];
                hasher.Add(u.Serial).Add(u.Definition.Id).Add(u.Number).Add((int)u.Status).Add(u.Assignment).Add(u.Odometer)
                    .Add(u.Condition).Add(u.Fuel).Add(u.Trips).Add(u.Since).Add(u.Ammo).Add(u.Home != null ? u.Home.Id : string.Empty).Add(u.ServiceOdometer);
            }

            for (int i = 0; i < _queue.Count; i++)
            {
                FleetOrder q = _queue[i];
                hasher.Add(q.Ticket).Add(q.Definition.Id).Add(q.TotalMinutes).Add(q.Remaining).Add(q.InBay).Add(q.Waited);
            }
        }

        private static double Finite(double value, double fallback) => double.IsNaN(value) || double.IsInfinity(value) ? fallback : value;
    }
}
