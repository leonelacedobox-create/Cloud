using System.Globalization;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Industry.Power
{
    /// <summary>Fuente instalada en la red de retaguardia: acometida fija o grupo electrógeno.</summary>
    public sealed class Generator
    {
        internal Generator(GeneratorDefinition definition, int serial)
        {
            Definition = definition;
            Serial = serial;
            Enabled = true;
            CapacityKw = definition.CapacityKw;
            Callsign = definition.Fixed ? definition.Abbreviation : definition.Abbreviation + "-" + serial.ToString(CultureInfo.InvariantCulture);
        }

        public GeneratorDefinition Definition { get; }

        public int Serial { get; }

        private string _key;

        /// <summary>Clave persistente ("gen.diesel.60#1"). Tipo y número no cambian: se compone una vez (0.0.69).</summary>
        public string Key => _key ?? (_key = Definition.Id + "#" + Serial.ToString(CultureInfo.InvariantCulture));

        /// <summary>Indicativo ("GE-1"; la acometida usa su abreviatura).</summary>
        public string Callsign { get; }

        public bool Fixed => Definition.Fixed;

        /// <summary>En servicio por orden del mando (la acometida siempre lo está).</summary>
        public bool Enabled { get; internal set; }

        /// <summary>Capacidad vigente (kW): la nominal o la restringida de la acometida. Derivada.</summary>
        public double CapacityKw { get; internal set; }

        /// <summary>Potencia que entrega en el ciclo en curso (kW).</summary>
        public double OutputKw { get; internal set; }

        /// <summary>Energía entregada en toda la campaña (kWh; una hora = 60 s de simulación).</summary>
        public double EnergyKwh { get; internal set; }

        /// <summary>Gasóleo quemado en toda la campaña (L).</summary>
        public double FuelUsed { get; internal set; }

        /// <summary>Parado en taller por revisión o avería (0.0.23). Derivado del servicio técnico.</summary>
        public bool OutOfService { get; internal set; }

        /// <summary>Multiplicador de consumo por revisión vencida (0.0.23). Derivado del servicio técnico.</summary>
        public double FuelFactor { get; internal set; } = 1;

        /// <summary>En marcha si hay demanda: en servicio por orden del mando y no parado en taller.</summary>
        public bool Runnable => Enabled && !OutOfService;

        /// <summary>Fracción de su capacidad que entrega.</summary>
        public double LoadFraction => CapacityKw > 0 ? OutputKw / CapacityKw : 0;

        public override string ToString() => Callsign;
    }
}
