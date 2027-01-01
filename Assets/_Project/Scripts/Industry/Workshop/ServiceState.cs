using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Power;

namespace Retaguardia.Industry.Workshop
{
    /// <summary>Activo sujeto a revisión de taller (0.0.23).</summary>
    public enum ServiceAssetKind
    {
        /// <summary>Grupo electrógeno: revisión por horas de marcha y parada en taller.</summary>
        Generator = 0,

        /// <summary>Vehículo de un servicio del parque móvil: revisión por kilómetros, entre salidas.</summary>
        Vehicle = 1,
    }

    /// <summary>Estado de revisión de un activo.</summary>
    public enum ServiceCondition
    {
        Serviceable = 0,
        Due = 1,
        Overdue = 2,
        Broken = 3,
        InService = 4,
    }

    /// <summary>
    /// Ficha de taller de un grupo electrógeno o del vehículo de un servicio de flota: uso desde
    /// la última revisión (horas de marcha o kilómetros), revisión en curso y avería por abandono.
    /// </summary>
    public sealed class ServiceRecord
    {
        private ItemBundle _repairCost;

        internal ServiceRecord(GeneratorDefinition generator, string key, string callsign)
        {
            Kind = ServiceAssetKind.Generator;
            Key = key;
            Callsign = callsign;
            Name = generator.Name;
            Interval = generator.ServiceHours;
            ServiceMinutes = generator.ServiceMinutes;
            Cost = generator.ServiceCost;
            GeneratorDefinition = generator;
        }

        internal ServiceRecord(MotorPoolDutyDefinition duty)
        {
            Kind = ServiceAssetKind.Vehicle;
            Key = duty.Id;
            Callsign = duty.Vehicle.Name;
            Name = duty.Name;
            Interval = duty.Vehicle.ServiceKm;
            ServiceMinutes = 0;
            Cost = duty.Vehicle.ServiceCost;
            Duty = duty;
        }

        public ServiceAssetKind Kind { get; }

        /// <summary>Clave persistente: la del grupo ("gen.diesel.60#1") o la del servicio de flota.</summary>
        public string Key { get; }

        /// <summary>Indicativo del grupo ("GE-1") o nombre del vehículo.</summary>
        public string Callsign { get; }

        /// <summary>Tipo de grupo o servicio de flota al que está asignado el vehículo.</summary>
        public string Name { get; }

        /// <summary>Intervalo de revisión: horas de marcha o kilómetros.</summary>
        public double Interval { get; }

        /// <summary>Minutos de parada en taller por revisión (0 en vehículos: se revisan entre salidas).</summary>
        public double ServiceMinutes { get; }

        /// <summary>Material de una revisión ordinaria.</summary>
        public ItemBundle Cost { get; }

        public GeneratorDefinition GeneratorDefinition { get; }

        public MotorPoolDutyDefinition Duty { get; }

        /// <summary>Grupo de la red enlazado a la ficha (derivado; nulo en vehículos).</summary>
        public Generator Generator { get; internal set; }

        /// <summary>Uso desde la última revisión (horas o kilómetros).</summary>
        public double Usage { get; internal set; }

        /// <summary>Uso acumulado desde que Base Central lleva las revisiones.</summary>
        public double TotalUsage { get; internal set; }

        public int Services { get; internal set; }

        public int Breakdowns { get; internal set; }

        /// <summary>Minutos de campaña que faltan para terminar la revisión en curso.</summary>
        public double Remaining { get; internal set; }

        /// <summary>La revisión en curso es una reparación tras avería.</summary>
        public bool Repair { get; internal set; }

        /// <summary>Averiado por falta de revisión: fuera de servicio hasta repararlo.</summary>
        public bool Broken { get; internal set; }

        internal bool OverdueReported { get; set; }

        internal bool ShortReported { get; set; }

        public bool IsGenerator => Kind == ServiceAssetKind.Generator;

        public bool InService => Remaining > 1e-9;

        /// <summary>Disponible para marchar o salir (ni en revisión ni averiado).</summary>
        public bool Available => !InService && !Broken;

        /// <summary>Fracción de intervalo consumida (1 = revisión vencida; 1.5 = avería).</summary>
        public double Wear => Interval > 0 ? Usage / Interval : 0;

        public ServiceCondition Condition
        {
            get
            {
                if (InService) return ServiceCondition.InService;
                if (Broken) return ServiceCondition.Broken;
                if (Usage + 1e-9 >= Interval) return ServiceCondition.Overdue;
                if (Usage + 1e-9 >= Interval * ServiceState.DueFraction) return ServiceCondition.Due;
                return ServiceCondition.Serviceable;
            }
        }

        /// <summary>Multiplicador de consumo de gasóleo por revisión vencida.</summary>
        public double FuelFactor => Condition == ServiceCondition.Overdue ? (IsGenerator ? ServiceState.GeneratorOverdueFuel : ServiceState.VehicleOverdueFuel) : 1;

        /// <summary>Material de una reparación tras avería (el doble).</summary>
        public ItemBundle RepairCost => _repairCost ?? (_repairCost = Cost.Scale(ServiceState.RepairFactor));

        /// <summary>Material de la próxima intervención: el doble si es una reparación.</summary>
        public ItemBundle NextCost => Broken ? RepairCost : Cost;

        /// <summary>Minutos de parada de la próxima intervención.</summary>
        public double NextMinutes => Broken ? ServiceMinutes * ServiceState.RepairFactor : ServiceMinutes;

        /// <summary>Uso hasta la avería por abandono.</summary>
        public double BreakdownAt => Interval * ServiceState.BreakdownFraction;

        public string Unit => IsGenerator ? "H" : "KM";

        /// <summary>Ficha sin uso ni revisiones (antes de restaurar una partida).</summary>
        internal void Reset()
        {
            Usage = 0;
            TotalUsage = 0;
            Services = 0;
            Breakdowns = 0;
            Remaining = 0;
            Repair = false;
            Broken = false;
            OverdueReported = false;
            ShortReported = false;
        }

        public override string ToString() => Callsign;
    }

    /// <summary>
    /// Servicio técnico de Base Central (0.0.23). Con el taller divisional trasladado al frente,
    /// las revisiones de los grupos electrógenos (por horas de marcha) y de los vehículos del parque
    /// móvil (por kilómetros) corren a cargo de la retaguardia y consumen repuestos, rodamientos y
    /// filtros. Una revisión vencida sube el consumo de gasóleo; a 1.5 intervalos el activo se
    /// avería y queda fuera de servicio hasta repararlo con el doble de material.
    /// </summary>
    public sealed class ServiceState : ISaveParticipant, IStateHashContributor
    {
        public const string Unlock = "unl.lines.workshop";

        public const string Callsign = "JEFE DE TALLER";

        /// <summary>Desde esta fracción del intervalo la revisión es PRÓXIMA y el taller la programa.</summary>
        public const double DueFraction = 0.9;

        /// <summary>Fracción del intervalo a la que el activo sin revisar se avería.</summary>
        public const double BreakdownFraction = 1.5;

        /// <summary>Consumo de un grupo con la revisión vencida (inyectores y filtros sucios).</summary>
        public const double GeneratorOverdueFuel = 1.15;

        /// <summary>Consumo de un vehículo con la revisión vencida.</summary>
        public const double VehicleOverdueFuel = 1.2;

        /// <summary>Material y parada de una reparación tras avería frente a una revisión.</summary>
        public const double RepairFactor = 2;

        private readonly List<ServiceRecord> _records = new List<ServiceRecord>();
        private readonly DefinitionTable<GeneratorDefinition> _generators;
        private int _generatorRecords;

        public ServiceState(DefinitionTable<GeneratorDefinition> generators, DefinitionTable<MotorPoolDutyDefinition> duties)
        {
            _generators = generators ?? throw new ArgumentNullException(nameof(generators));
            if (duties == null) throw new ArgumentNullException(nameof(duties));
            foreach (MotorPoolDutyDefinition d in duties)
            {
                if (d.Vehicle.NeedsService) _records.Add(new ServiceRecord(d));
            }
        }

        /// <summary>Grupos (por orden de alta) y después vehículos (por orden de catálogo).</summary>
        public IReadOnlyList<ServiceRecord> Records => _records;

        /// <summary>El jefe de taller programa las revisiones debidas si hay material.</summary>
        public bool Auto { get; internal set; } = true;

        public int ServicesDone { get; internal set; }

        public int Repairs { get; internal set; }

        public int Breakdowns { get; internal set; }

        /// <summary>Cambia con cada variación visible (paneles con caché).</summary>
        public long Revision { get; private set; }

        public static bool IsActive(SimulationContext context) => LineOrders.IsUnlocked(context, Unlock);

        public ServiceRecord Find(string key)
        {
            for (int i = 0; i < _records.Count; i++)
            {
                if (_records[i].Key == key) return _records[i];
            }

            return null;
        }

        /// <summary>Ficha del grupo (la crea al darlo de alta en la red).</summary>
        internal ServiceRecord Track(Generator generator)
        {
            ServiceRecord r = Find(generator.Key);
            if (r == null)
            {
                r = new ServiceRecord(generator.Definition, generator.Key, generator.Callsign);
                _records.Insert(_generatorRecords++, r);
                Revision++;
            }

            r.Generator = generator;
            return r;
        }

        /// <summary>Vuelca el estado de cada ficha en su grupo: parado en taller o averiado, consumo extra.</summary>
        internal void Apply(bool active)
        {
            for (int i = 0; i < _generatorRecords; i++)
            {
                ServiceRecord r = _records[i];
                Generator g = r.Generator;
                if (g == null) continue;
                g.OutOfService = active && !r.Available;
                g.FuelFactor = active ? r.FuelFactor : 1;
            }
        }

        internal void Touch() => Revision++;

        internal int GeneratorRecords => _generatorRecords;

        /// <summary>Fichas restauradas sin enlace con su grupo: el taller las enlaza en el ciclo siguiente.</summary>
        internal bool Relink { get; set; }

        public static string Num(double value) => value.ToString("0", CultureInfo.InvariantCulture);

        public static string Usage(ServiceRecord r, double value) => Num(Math.Floor(value + 1e-9)) + " " + r.Unit;

        /// <summary>El mismo texto que <see cref="Usage"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.91).</summary>
        public static TextComposer AddUsage(TextComposer into, ServiceRecord r, double value)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            return into.Add(Math.Floor(value + 1e-9), "0").Add(' ').Add(r.Unit);
        }

        public static string Label(ServiceCondition condition)
        {
            switch (condition)
            {
                case ServiceCondition.Due: return "REVISIÓN PRÓXIMA";
                case ServiceCondition.Overdue: return "REVISIÓN VENCIDA";
                case ServiceCondition.Broken: return "AVERIADO";
                case ServiceCondition.InService: return "EN REVISIÓN";
                default: return "EN SERVICIO";
            }
        }

        public string SaveKey => "ind.service";

        public JsonObject CaptureState()
        {
            var records = new JsonArray();
            for (int i = 0; i < _records.Count; i++)
            {
                ServiceRecord r = _records[i];
                records.Add(new JsonObject()
                    .Set("key", r.Key)
                    .Set("kind", (int)r.Kind)
                    .Set("usage", r.Usage)
                    .Set("total", r.TotalUsage)
                    .Set("services", r.Services)
                    .Set("breakdowns", r.Breakdowns)
                    .Set("remaining", r.Remaining)
                    .Set("repair", r.Repair)
                    .Set("broken", r.Broken)
                    .Set("overdue", r.OverdueReported)
                    .Set("short", r.ShortReported));
            }

            return new JsonObject()
                .Set("auto", Auto)
                .Set("services", ServicesDone)
                .Set("repairs", Repairs)
                .Set("breakdowns", Breakdowns)
                .Set("records", records);
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            Auto = state.GetBool("auto", true);
            ServicesDone = Math.Max(0, state.GetInt("services", 0));
            Repairs = Math.Max(0, state.GetInt("repairs", 0));
            Breakdowns = Math.Max(0, state.GetInt("breakdowns", 0));
            // Las fichas de grupos se rehacen en el orden guardado; las que ya existían conservan su identidad.
            List<ServiceRecord> previous = _records.GetRange(0, _generatorRecords);
            _records.RemoveRange(0, _generatorRecords);
            _generatorRecords = 0;
            for (int i = 0; i < _records.Count; i++) _records[i].Reset();
            foreach (JsonValue v in state.GetArray("records", true).Items)
            {
                JsonObject o = v.AsObject();
                string key = o.GetString("key", string.Empty);
                ServiceRecord r = Find(key);
                if (r == null && o.GetInt("kind", 0) == (int)ServiceAssetKind.Generator)
                {
                    r = previous.Find(x => x.Key == key);
                    if (r != null)
                    {
                        r.Reset();
                        _records.Insert(_generatorRecords++, r);
                    }
                    else
                    {
                        r = RestoreGenerator(key);
                    }
                }

                if (r == null)
                {
                    context.Warn("FICHA DE TALLER SIN ACTIVO EN CATÁLOGO: " + key);
                    continue;
                }

                r.Usage = Math.Max(0, o.GetDouble("usage", 0));
                r.TotalUsage = Math.Max(r.Usage, o.GetDouble("total", 0));
                r.Services = Math.Max(0, o.GetInt("services", 0));
                r.Breakdowns = Math.Max(0, o.GetInt("breakdowns", 0));
                r.Remaining = Math.Max(0, o.GetDouble("remaining", 0));
                r.Repair = o.GetBool("repair", false);
                r.Broken = o.GetBool("broken", false);
                r.OverdueReported = o.GetBool("overdue", false);
                r.ShortReported = o.GetBool("short", false);
            }

            Relink = true;
            Revision++;
        }

        /// <summary>Ficha de un grupo guardado ("gen.diesel.60#2"); el enlace con el grupo lo rehace el taller.</summary>
        private ServiceRecord RestoreGenerator(string key)
        {
            int hash = key.LastIndexOf('#');
            if (hash <= 0) return null;
            GeneratorDefinition def;
            int serial;
            if (!_generators.TryGet(key.Substring(0, hash), out def) || !def.NeedsService) return null;
            if (!int.TryParse(key.Substring(hash + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out serial)) return null;
            var r = new ServiceRecord(def, key, def.Abbreviation + "-" + serial.ToString(CultureInfo.InvariantCulture));
            _records.Insert(_generatorRecords++, r);
            return r;
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Auto).Add(ServicesDone).Add(Repairs).Add(Breakdowns).Add(_records.Count);
            for (int i = 0; i < _records.Count; i++)
            {
                ServiceRecord r = _records[i];
                hasher.Add(r.Key).Add(r.Usage).Add(r.TotalUsage).Add(r.Services).Add(r.Breakdowns).Add(r.Remaining)
                    .Add(r.Repair).Add(r.Broken).Add(r.OverdueReported).Add(r.ShortReported);
            }
        }
    }
}
