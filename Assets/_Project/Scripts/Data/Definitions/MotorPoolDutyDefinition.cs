using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Servicio del parque móvil al que se liga un servicio periódico de flota (0.0.22).</summary>
    public enum DutyService
    {
        /// <summary>Enlace con el Alto Mando: recoge el cupo de gasóleo.</summary>
        Ration = 0,

        /// <summary>Recogida de vainas servidas en el frente: trae cada remesa.</summary>
        Casings = 1,
    }

    /// <summary>
    /// Servicio periódico del parque móvil de Base Central (0.0.22). Con su autorización concedida,
    /// cada salida gasta del depósito propio distancia × consumo del vehículo; sin gasóleo para el
    /// viaje, el servicio se cancela y lo que traía no llega.
    /// </summary>
    public sealed class MotorPoolDutyDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        public VehicleDefinition Vehicle { get; internal set; }

        /// <summary>Recorrido de ida y vuelta por salida.</summary>
        public double DistanceKm { get; internal set; }

        public DutyService Service { get; internal set; }

        /// <summary>Desde esta autorización la flota se abastece del depósito propio.</summary>
        public string RequiredUnlock { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        /// <summary>Litros de gasóleo por salida sin modificadores.</summary>
        public double Liters => DistanceKm * Vehicle.FuelPer100Km / 100.0;
    }
}
