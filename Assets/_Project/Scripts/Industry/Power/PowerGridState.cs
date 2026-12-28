using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Industry.Power
{
    /// <summary>
    /// Red eléctrica de retaguardia de Base Central: fuentes instaladas, disyuntor general,
    /// sobrecarga acumulada, deslastre y cupo de combustible. Las cifras de demanda y capacidad
    /// se derivan cada ciclo y no se guardan.
    /// </summary>
    public sealed class PowerGridState : ISaveParticipant, IStateHashContributor
    {
        /// <summary>Segundos de sobrecarga que toleran los grupos antes de abrir el disyuntor.</summary>
        public const double TripGraceSeconds = 3;

        /// <summary>Duración del apagón tras abrir el disyuntor (rearme).</summary>
        public const double BlackoutSeconds = 10;

        /// <summary>Intervalo del cupo de combustible del Alto Mando (8 h de campaña).</summary>
        public const double RationIntervalSeconds = 480;

        /// <summary>Litros de gasóleo por cupo.</summary>
        public const double RationLiters = 60;

        /// <summary>Segundos sin deslastre antes de dar la carga por restablecida.</summary>
        public const double ShedQuietSeconds = 5;

        /// <summary>Autorización que pone en marcha grupos y cupo.</summary>
        public const string GridUnlock = "unl.power.grid";

        private readonly List<Generator> _generators = new List<Generator>();

        public PowerGridState(DefinitionTable<GeneratorDefinition> definitions)
        {
            Definitions = definitions ?? throw new ArgumentNullException(nameof(definitions));
            AddFixed();
        }

        public DefinitionTable<GeneratorDefinition> Definitions { get; }

        public IReadOnlyList<Generator> Generators => _generators;

        /// <summary>Se incrementa al instalar o reconfigurar fuentes.</summary>
        public long Revision { get; private set; }

        /// <summary>Disyuntor general abierto: solo la barra de prioridad ALTA en servicio.</summary>
        public bool Tripped { get; internal set; }

        /// <summary>Segundos hasta el rearme del disyuntor.</summary>
        public double TripRemaining { get; internal set; }

        /// <summary>Segundos seguidos con demanda por encima de la capacidad.</summary>
        public double OverloadSeconds { get; internal set; }

        /// <summary>Segundos acumulados hacia el siguiente cupo de combustible.</summary>
        public double RationSeconds { get; internal set; }

        /// <summary>Aperturas del disyuntor en toda la campaña.</summary>
        public int Trips { get; internal set; }

        /// <summary>Grupos parados por falta de gasóleo (ya informado).</summary>
        public bool FuelOut { get; internal set; }

        /// <summary>La acometida civil trabaja con su capacidad restringida (subestación saturada).</summary>
        public bool CivilRestricted { get; internal set; }

        /// <summary>Deslastre activo (ya informado).</summary>
        public bool ShedActive { get; internal set; }

        /// <summary>Segundos seguidos sin líneas deslastradas mientras el deslastre consta activo.</summary>
        public double ShedQuiet { get; internal set; }

        // Derivados de cada ciclo.

        /// <summary>Potencia disponible: acometida + grupos en servicio con gasóleo.</summary>
        public double CapacityKw { get; internal set; }

        /// <summary>Potencia de la acometida fija.</summary>
        public double FixedKw { get; internal set; }

        /// <summary>Potencia que piden las líneas con ciclo en curso (antes de cortes).</summary>
        public double DemandKw { get; internal set; }

        /// <summary>Potencia pedida por las líneas de prioridad ALTA.</summary>
        public double HighDemandKw { get; internal set; }

        /// <summary>Potencia entregada tras cortes.</summary>
        public double ServedKw { get; internal set; }

        /// <summary>Consumo instantáneo de gasóleo en litros por hora de campaña.</summary>
        public double FuelPerHour { get; internal set; }

        /// <summary>
        /// Consumo de gasóleo que tendrían los grupos en servicio sin racionamiento, al reparto de la
        /// demanda del ciclo (derivado, 0.0.22): base de la autonomía del jefe de combustibles.
        /// </summary>
        public double ProjectedFuelPerHour { get; internal set; }

        /// <summary>Líneas sin grupos por el régimen de racionamiento en este ciclo (0.0.22).</summary>
        public int RationedLines { get; internal set; }

        /// <summary>Régimen de combustible con el que se repartió la carga en el último ciclo (derivado).</summary>
        public Fuel.FuelRegime RationRegime { get; internal set; }

        /// <summary>Litros por debajo de los cuales los grupos no queman (reserva de flota vigente).</summary>
        public double FuelFloor { get; internal set; }

        /// <summary>Líneas deslastradas en este ciclo.</summary>
        public int ShedLines { get; internal set; }

        /// <summary>Líneas sin energía en este ciclo (cualquier motivo).</summary>
        public int UnpoweredLines { get; internal set; }

        /// <summary>El cuadro de deslastre automático está instalado.</summary>
        public bool SheddingInstalled { get; internal set; }

        public bool Overloaded => DemandKw > CapacityKw + 1e-9;

        public int CountOf(string typeId)
        {
            int n = 0;
            for (int i = 0; i < _generators.Count; i++)
            {
                if (_generators[i].Definition.Id == typeId) n++;
            }

            return n;
        }

        public bool TryGet(string key, out Generator generator)
        {
            for (int i = 0; i < _generators.Count; i++)
            {
                if (_generators[i].Key == key)
                {
                    generator = _generators[i];
                    return true;
                }
            }

            generator = null;
            return false;
        }

        /// <summary>Capacidad nominal de todas las fuentes en servicio (con o sin gasóleo; sin las paradas en taller).</summary>
        public double InstalledKw
        {
            get
            {
                double kw = 0;
                for (int i = 0; i < _generators.Count; i++)
                {
                    if (_generators[i].Runnable) kw += _generators[i].CapacityKw;
                }

                return kw;
            }
        }

        internal Generator Add(GeneratorDefinition definition)
        {
            int serial = 1;
            for (int i = 0; i < _generators.Count; i++)
            {
                if (_generators[i].Definition.Id == definition.Id && _generators[i].Serial >= serial) serial = _generators[i].Serial + 1;
            }

            var g = new Generator(definition, serial);
            _generators.Add(g);
            Touch();
            return g;
        }

        internal void Touch() => Revision++;

        private void AddFixed()
        {
            foreach (GeneratorDefinition def in Definitions)
            {
                if (def.Fixed) _generators.Add(new Generator(def, 1));
            }
        }

        public string SaveKey => "ind.power";

        public JsonObject CaptureState()
        {
            var gens = new JsonArray();
            foreach (Generator g in _generators)
            {
                var o = new JsonObject();
                o.Set("type", g.Definition.Id);
                o.Set("serial", g.Serial);
                o.Set("enabled", g.Enabled);
                o.Set("energy", g.EnergyKwh);
                o.Set("fuel", g.FuelUsed);
                if (g.OutputKw > 0) o.Set("out", g.OutputKw);
                gens.Add(o);
            }

            var root = new JsonObject();
            root.Set("generators", gens);
            root.Set("tripped", Tripped);
            root.Set("tripRemaining", TripRemaining);
            root.Set("overload", OverloadSeconds);
            root.Set("ration", RationSeconds);
            root.Set("trips", Trips);
            root.Set("fuelOut", FuelOut);
            root.Set("shedActive", ShedActive);
            root.Set("shedQuiet", ShedQuiet);
            root.Set("civilRestricted", CivilRestricted);
            // Lecturas del último ciclo (0.0.51): derivadas, pero el panel y quien decide sobre la red las leen
            // nada más cargar, antes del primer ciclo.
            root.Set("cycle", new JsonObject().Set("cap", CapacityKw).Set("fixed", FixedKw).Set("demand", DemandKw).Set("high", HighDemandKw)
                .Set("served", ServedKw).Set("fuelH", FuelPerHour).Set("projH", ProjectedFuelPerHour).Set("floor", FuelFloor).Set("rationed", RationedLines)
                .Set("regime", (int)RationRegime).Set("shed", ShedLines).Set("unpowered", UnpoweredLines));
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            _generators.Clear();
            AddFixed();
            JsonArray gens = state.GetArray("generators", true);
            for (int i = 0; i < gens.Count; i++)
            {
                JsonObject o = gens[i].AsObject();
                string type = o.GetString("type", string.Empty);
                GeneratorDefinition def;
                if (!Definitions.TryGet(type, out def))
                {
                    context.Warn("FUENTE DE ENERGÍA RETIRADA DEL CATÁLOGO: " + type + ". DESMONTADA");
                    continue;
                }

                Generator g;
                if (def.Fixed)
                {
                    if (!TryGet(def.Id + "#1", out g)) continue;
                }
                else
                {
                    g = new Generator(def, Math.Max(1, o.GetInt("serial", i + 1)));
                    g.Enabled = o.GetBool("enabled", true);
                    _generators.Add(g);
                }

                g.EnergyKwh = Math.Max(0, o.GetDouble("energy", 0));
                g.FuelUsed = Math.Max(0, o.GetDouble("fuel", 0));
                g.OutputKw = Math.Max(0, Math.Min(g.CapacityKw, o.GetDouble("out", 0)));
            }

            Tripped = state.GetBool("tripped", false);
            TripRemaining = Tripped ? Math.Max(0, Math.Min(BlackoutSeconds, state.GetDouble("tripRemaining", 0))) : 0;
            OverloadSeconds = Math.Max(0, Math.Min(TripGraceSeconds, state.GetDouble("overload", 0)));
            RationSeconds = Math.Max(0, Math.Min(RationIntervalSeconds, state.GetDouble("ration", 0)));
            Trips = Math.Max(0, state.GetInt("trips", 0));
            FuelOut = state.GetBool("fuelOut", false);
            ShedActive = state.GetBool("shedActive", false);
            ShedQuiet = Math.Max(0, state.GetDouble("shedQuiet", 0));
            CivilRestricted = state.GetBool("civilRestricted", false);
            // La acometida restringida rige desde la carga, no desde el primer ciclo (0.0.51).
            for (int i = 0; i < _generators.Count; i++)
            {
                Generator g = _generators[i];
                if (g.Fixed && g.Definition.HasRestriction) g.CapacityKw = CivilRestricted ? g.Definition.RestrictedKw : g.Definition.CapacityKw;
            }

            JsonObject cycle = state.Has("cycle") ? state.GetObject("cycle") : new JsonObject();
            CapacityKw = Math.Max(0, cycle.GetDouble("cap", 0));
            FixedKw = Math.Max(0, cycle.GetDouble("fixed", 0));
            DemandKw = Math.Max(0, cycle.GetDouble("demand", 0));
            HighDemandKw = Math.Max(0, cycle.GetDouble("high", 0));
            ServedKw = Math.Max(0, cycle.GetDouble("served", 0));
            FuelPerHour = Math.Max(0, cycle.GetDouble("fuelH", 0));
            ProjectedFuelPerHour = Math.Max(0, cycle.GetDouble("projH", 0));
            FuelFloor = Math.Max(0, cycle.GetDouble("floor", 0));
            RationedLines = Math.Max(0, cycle.GetInt("rationed", 0));
            RationRegime = (Fuel.FuelRegime)Math.Max(0, Math.Min(2, cycle.GetInt("regime", 0)));
            ShedLines = Math.Max(0, cycle.GetInt("shed", 0));
            UnpoweredLines = Math.Max(0, cycle.GetInt("unpowered", 0));
            Touch();
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(_generators.Count);
            foreach (Generator g in _generators)
            {
                hasher.Add(g.Key).Add(g.Enabled).Add(g.EnergyKwh).Add(g.FuelUsed);
            }

            hasher.Add(Tripped).Add(TripRemaining).Add(OverloadSeconds).Add(RationSeconds).Add(Trips).Add(FuelOut).Add(ShedActive).Add(ShedQuiet).Add(CivilRestricted);
        }
    }
}
