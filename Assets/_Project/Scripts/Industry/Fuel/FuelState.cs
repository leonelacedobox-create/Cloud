using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Lines;

namespace Retaguardia.Industry.Fuel
{
    /// <summary>Régimen de los grupos electrógenos (0.0.22).</summary>
    public enum FuelRegime
    {
        /// <summary>Los grupos alimentan a todas las líneas.</summary>
        Free = 0,

        /// <summary>Los grupos solo alimentan las barras de prioridad NORMAL y ALTA.</summary>
        Rationed = 1,

        /// <summary>Los grupos solo alimentan la barra de prioridad ALTA.</summary>
        Minimum = 2,
    }

    /// <summary>Historial de un servicio del parque móvil.</summary>
    public sealed class DutyRecord
    {
        internal DutyRecord(MotorPoolDutyDefinition definition)
        {
            Definition = definition;
        }

        public MotorPoolDutyDefinition Definition { get; }

        public int Runs { get; internal set; }

        public int Missed { get; internal set; }

        /// <summary>Litros consumidos por el servicio en la campaña.</summary>
        public double Liters { get; internal set; }

        /// <summary>La última salida se canceló por falta de gasóleo.</summary>
        public bool LastMissed { get; internal set; }
    }

    /// <summary>
    /// Combustible de Base Central (0.0.22): reserva de flota que los grupos no pueden quemar,
    /// régimen de racionamiento de los grupos (por orden o automático por autonomía) y salidas del
    /// parque móvil. Todo se activa con la autorización de la refinería de diésel; antes, el Alto
    /// Mando abastece a la flota y los grupos queman sin restricción.
    /// </summary>
    public sealed class FuelState : ISaveParticipant, IStateHashContributor
    {
        public const string Unlock = "unl.lines.diesel";

        public const string Callsign = "JEFE DE COMBUSTIBLES";

        /// <summary>Reserva de flota inicial: dos salidas de enlace y algo de margen.</summary>
        public const double DefaultReserve = 40;

        public const double ReserveStep = 20;

        /// <summary>Régimen automático: entra en RACIONADO por debajo de 8 h de autonomía de grupos y sale por encima de 16 h.</summary>
        public const double RationEnterHours = 8;

        public const double RationExitHours = 16;

        /// <summary>Régimen automático: entra en MÍNIMO por debajo de 3 h y vuelve a RACIONADO por encima de 6 h.</summary>
        public const double MinimumEnterHours = 3;

        public const double MinimumExitHours = 6;

        /// <summary>Aviso de autonomía baja de los grupos.</summary>
        public const double LowAutonomyHours = 4;

        /// <summary>
        /// Cupo de gasóleo del Alto Mando para los grupos con el racionamiento autorizado: la
        /// autorización llega porque el frente se queda el combustible (0.0.22).
        /// </summary>
        public const double QuotaFactor = 0.5;

        /// <summary>Litros trasvasados del perímetro a rendimiento pleno.</summary>
        public const double PerimeterFullLiters = 600;

        /// <summary>Litros trasvasados con los que el perímetro queda agotado.</summary>
        public const double PerimeterDepletedLiters = 1200;

        /// <summary>Rendimiento del trasvase con el perímetro agotado (vehículos del perímetro exterior).</summary>
        public const double PerimeterFloor = 0.2;

        /// <summary>Rendimiento de las cuadrillas de trasvase.</summary>
        public const string PerimeterStat = "manual.fuel.yield";

        public const string PerimeterSource = "fuel:perimeter";

        private readonly List<DutyRecord> _duties = new List<DutyRecord>();

        public FuelState(DefinitionTable<MotorPoolDutyDefinition> duties)
        {
            if (duties == null) throw new ArgumentNullException(nameof(duties));
            foreach (MotorPoolDutyDefinition d in duties) _duties.Add(new DutyRecord(d));
        }

        public IReadOnlyList<DutyRecord> Duties => _duties;

        /// <summary>Litros que los grupos no pueden quemar: reservados para el parque móvil.</summary>
        public double FleetReserve { get; internal set; } = DefaultReserve;

        /// <summary>Régimen ordenado por el mando (se aplica si <see cref="Auto"/> es falso).</summary>
        public FuelRegime Regime { get; internal set; }

        /// <summary>El jefe de combustibles fija el régimen según la autonomía de los grupos.</summary>
        public bool Auto { get; internal set; } = true;

        /// <summary>Régimen vigente en la red.</summary>
        public FuelRegime Effective { get; internal set; }

        /// <summary>Aviso de autonomía baja ya emitido.</summary>
        public bool LowAutonomy { get; internal set; }

        /// <summary>Aviso de gasóleo por debajo de la reserva ya emitido.</summary>
        public bool ReserveBreached { get; internal set; }

        /// <summary>Litros consumidos por el parque móvil en la campaña.</summary>
        public double FleetFuel { get; internal set; }

        /// <summary>Salidas canceladas por falta de gasóleo.</summary>
        public int Missed { get; internal set; }

        /// <summary>Cambios de régimen (por orden o automáticos).</summary>
        public int RegimeChanges { get; internal set; }

        /// <summary>Horas de autonomía de los grupos con el gasóleo por encima de la reserva al consumo sin racionar (derivado).</summary>
        public double AutonomyHours { get; internal set; } = double.PositiveInfinity;

        /// <summary>Se incrementa con cada orden o cambio de régimen (para la presentación).</summary>
        public long Revision { get; private set; }

        /// <summary>Gasóleo trasvasado por las cuadrillas desde el inicio de la campaña (0.0.22).</summary>
        public double Siphoned { get; internal set; }

        /// <summary>Rendimiento vigente del trasvase (1 con el perímetro intacto).</summary>
        public double PerimeterYield => PerimeterFactor(Siphoned);


        public static bool IsActive(SimulationContext context) => LineOrders.IsUnlocked(context, Unlock);

        /// <summary>Litros por debajo de los cuales los grupos se paran (0 sin la autorización).</summary>
        public double GeneratorFloor(SimulationContext context) => IsActive(context) ? FleetReserve : 0;

        public DutyRecord Of(DutyService service)
        {
            for (int i = 0; i < _duties.Count; i++)
            {
                if (_duties[i].Definition.Service == service) return _duties[i];
            }

            return null;
        }

        /// <summary>
        /// Rendimiento del trasvase con <paramref name="siphoned"/> litros recuperados: pleno hasta
        /// 600 L, cae linealmente hasta el 20 % a los 1200 L; en escalones de 5 puntos.
        /// </summary>
        public static double PerimeterFactor(double siphoned)
        {
            double t = (siphoned - PerimeterFullLiters) / (PerimeterDepletedLiters - PerimeterFullLiters);
            double f = 1 - (1 - PerimeterFloor) * Math.Max(0, Math.Min(1, t));
            return Math.Max(PerimeterFloor, Math.Round(f * 20) / 20);
        }

        /// <summary>Entrega de un puesto manual: el gasóleo trasvasado agota el perímetro.</summary>
        internal static void Siphon(SimulationContext context, ItemId item, double accepted)
        {
            FuelState state;
            if (accepted <= 0 || !context.Services.TryGet(out state)) return;
            EconomyState economy = context.Services.Get<EconomyState>();
            ItemId fuel;
            if (!economy.Catalog.TryGet(ItemKeys.Fuel, out fuel) || item != fuel) return;
            double before = state.PerimeterYield;
            state.Siphoned += accepted;
            double after = state.PerimeterYield;
            if (after.Equals(before)) return;
            state.ApplyPerimeter(context.Modifiers);
            state.Revision++;
            if (after <= PerimeterFloor)
            {
                context.Log.Priority(LogChannel.Logistics, Callsign, "PERÍMETRO AGOTADO: " + Num(state.Siphoned) + " L TRASVASADOS. LAS CUADRILLAS TRABAJAN EL PERÍMETRO EXTERIOR AL "
                    + Num(after * 100) + " % DE RENDIMIENTO");
            }
            else if (Math.Floor(before * 4) != Math.Floor(after * 4))
            {
                context.Log.Routine(LogChannel.Logistics, Callsign, "TRASVASE DE COMBUSTIBLE: VEHÍCULOS DEL PERÍMETRO AGOTÁNDOSE. RENDIMIENTO DE LAS CUADRILLAS AL "
                    + Num(after * 100) + " % (" + Num(state.Siphoned) + " L TRASVASADOS)");
            }
        }

        /// <summary>Fuente de modificadores del perímetro según lo trasvasado.</summary>
        public void ApplyPerimeter(ModifierRegistry modifiers)
        {
            double f = PerimeterYield;
            if (f >= 1) modifiers.ClearSource(PerimeterSource);
            else modifiers.SetSource(PerimeterSource, new[] { new StatModifier(PerimeterStat, ModifierKind.Multiply, f) });
        }

        public static double LitersFor(MotorPoolDutyDefinition duty, ModifierRegistry modifiers) => duty.Liters * modifiers.Factor(StatKeys.FleetFuel);

        /// <summary>
        /// Salida del servicio ligado a <paramref name="service"/>: sin autorización (flota del Alto
        /// Mando) o sin servicio definido no gasta nada; con ella, saca el gasóleo del viaje del
        /// depósito (reserva incluida) o cancela la salida si no alcanza.
        /// </summary>
        internal bool Dispatch(DutyService service, SimulationContext context, out double liters)
        {
            liters = 0;
            DutyRecord d = Of(service);
            if (d == null || !LineOrders.IsUnlocked(context, d.Definition.RequiredUnlock)) return true;
            EconomyState economy = context.Services.Get<EconomyState>();
            ItemId fuel;
            if (!economy.Catalog.TryGet(ItemKeys.Fuel, out fuel)) return true;
            // Desde 0.0.23 el vehículo pasa revisiones de Base Central: averiado no sale y con la revisión vencida gasta más.
            Workshop.ServiceState workshop;
            Workshop.ServiceRecord vehicle = null;
            if (context.Services.TryGet(out workshop) && Workshop.ServiceState.IsActive(context)) vehicle = workshop.Find(d.Definition.Id);
            Revision++;
            if (vehicle != null && !vehicle.Available)
            {
                d.Missed++;
                d.LastMissed = true;
                Missed++;
                context.Counters.Increment(ProductionCounters.DutiesMissed);
                context.Log.Priority(LogChannel.Logistics, Callsign, d.Definition.Name + " CANCELADO: " + d.Definition.Vehicle.Name + " AVERIADO, FUERA DE SERVICIO. " + Consequence(service));
                return false;
            }

            double need = LitersFor(d.Definition, context.Modifiers) * (vehicle != null ? vehicle.FuelFactor : 1);
            double have = economy.Base.Get(fuel);
            if (have + 1e-9 < need)
            {
                d.Missed++;
                d.LastMissed = true;
                Missed++;
                context.Counters.Increment(ProductionCounters.DutiesMissed);
                context.Log.Priority(LogChannel.Logistics, Callsign, d.Definition.Name + " CANCELADO: " + d.Definition.Vehicle.Name + " SIN GASÓLEO PARA "
                    + Num(d.Definition.DistanceKm) + " KM (FALTAN " + Liters(need - have) + "). " + Consequence(service));
                return false;
            }

            economy.Base.Remove(fuel, need);
            liters = need;
            d.Runs++;
            d.Liters += need;
            d.LastMissed = false;
            FleetFuel += need;
            context.Counters.Add(ProductionCounters.FleetFuel, need);
            if (vehicle != null) Workshop.ServiceSystem.Drive(context, workshop, vehicle, d.Definition.DistanceKm);
            return true;
        }

        private static string Consequence(DutyService service)
        {
            switch (service)
            {
                case DutyService.Ration: return "CUPO DE GASÓLEO DEL ALTO MANDO NO RECOGIDO";
                case DutyService.Casings: return "REMESA DE VAINAS RETENIDA EN EL FRENTE";
                default: return "SERVICIO NO PRESTADO";
            }
        }

        internal void SetEffective(FuelRegime regime)
        {
            if (Effective == regime) return;
            Effective = regime;
            RegimeChanges++;
            Revision++;
        }

        internal void Touch() => Revision++;

        public static string Label(FuelRegime regime)
        {
            switch (regime)
            {
                case FuelRegime.Rationed: return "RACIONADO";
                case FuelRegime.Minimum: return "MÍNIMO";
                default: return "LIBRE";
            }
        }

        /// <summary>A quién alimentan los grupos en el régimen.</summary>
        public static string Scope(FuelRegime regime)
        {
            switch (regime)
            {
                case FuelRegime.Rationed: return "GRUPOS SOLO PARA PRIORIDAD NORMAL Y ALTA";
                case FuelRegime.Minimum: return "GRUPOS SOLO PARA PRIORIDAD ALTA";
                default: return "GRUPOS PARA TODAS LAS LÍNEAS";
            }
        }

        public static string Num(double value) => value.ToString("0", CultureInfo.InvariantCulture);

        public static string Liters(double value) => value.ToString("0.#", CultureInfo.InvariantCulture) + " L";

        public string SaveKey => "ind.fuel";

        public JsonObject CaptureState()
        {
            var duties = new JsonArray();
            for (int i = 0; i < _duties.Count; i++)
            {
                DutyRecord d = _duties[i];
                duties.Add(new JsonObject()
                    .Set("duty", d.Definition.Id)
                    .Set("runs", d.Runs)
                    .Set("missed", d.Missed)
                    .Set("liters", d.Liters)
                    .Set("lastMissed", d.LastMissed));
            }

            return new JsonObject()
                .Set("reserve", FleetReserve)
                .Set("regime", (int)Regime)
                .Set("auto", Auto)
                .Set("effective", (int)Effective)
                .Set("lowAutonomy", LowAutonomy)
                .Set("reserveBreached", ReserveBreached)
                .Set("fleetFuel", FleetFuel)
                .Set("missedTotal", Missed)
                .Set("regimeChanges", RegimeChanges)
                .Set("siphoned", Siphoned)
                .Set("duties", duties);
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            FleetReserve = Math.Max(0, state.GetDouble("reserve", DefaultReserve));
            Regime = Clamp(state.GetInt("regime", 0));
            Auto = state.GetBool("auto", true);
            Effective = Clamp(state.GetInt("effective", 0));
            LowAutonomy = state.GetBool("lowAutonomy", false);
            ReserveBreached = state.GetBool("reserveBreached", false);
            FleetFuel = Math.Max(0, state.GetDouble("fleetFuel", 0));
            Missed = Math.Max(0, state.GetInt("missedTotal", 0));
            RegimeChanges = Math.Max(0, state.GetInt("regimeChanges", 0));
            Siphoned = Math.Max(0, state.GetDouble("siphoned", 0));
            ApplyPerimeter(context.Simulation.Modifiers);
            foreach (JsonValue v in state.GetArray("duties", true).Items)
            {
                JsonObject o = v.AsObject();
                string id = o.GetString("duty", string.Empty);
                DutyRecord d = _duties.Find(x => x.Definition.Id == id);
                if (d == null)
                {
                    context.Warn("SERVICIO DE FLOTA RETIRADO DEL CATÁLOGO: " + id);
                    continue;
                }

                d.Runs = Math.Max(0, o.GetInt("runs", 0));
                d.Missed = Math.Max(0, o.GetInt("missed", 0));
                d.Liters = Math.Max(0, o.GetDouble("liters", 0));
                d.LastMissed = o.GetBool("lastMissed", false);
            }

            Revision++;
        }

        private static FuelRegime Clamp(int value) => value < 0 || value > (int)FuelRegime.Minimum ? FuelRegime.Free : (FuelRegime)value;

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(FleetReserve).Add((int)Regime).Add(Auto).Add((int)Effective).Add(LowAutonomy).Add(ReserveBreached).Add(FleetFuel).Add(Missed).Add(RegimeChanges).Add(Siphoned);
            for (int i = 0; i < _duties.Count; i++)
            {
                DutyRecord d = _duties[i];
                hasher.Add(d.Definition.Id).Add(d.Runs).Add(d.Missed).Add(d.Liters).Add(d.LastMissed);
            }
        }
    }
}
