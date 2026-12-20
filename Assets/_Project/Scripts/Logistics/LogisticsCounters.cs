namespace Retaguardia.Logistics
{
    /// <summary>Claves de contadores de campaña de Logística.</summary>
    public static class LogisticsCounters
    {
        /// <summary>Palés cargados montados en el muelle.</summary>
        public const string Pallets = "log.pallets";

        /// <summary>Cajas cerradas paletizadas (sacadas del polvorín).</summary>
        public const string PalletizedBoxes = "log.pallets.boxes";

        /// <summary>Palés vacíos armados con chatarra.</summary>
        public const string Frames = "log.pallets.frames";

        /// <summary>Segundos de equipo de muelle con un palé terminado a la espera de posición libre.</summary>
        public const string HeldSeconds = "log.dock.held";

        /// <summary>Bloqueos de ruta producidos (0.0.26).</summary>
        public const string RouteBlocks = "log.routes.blocks";

        /// <summary>Bloqueos despejados por zapadores.</summary>
        public const string RouteCleared = "log.routes.cleared";

        /// <summary>Daños de firme producidos.</summary>
        public const string RouteDamage = "log.routes.damage";

        /// <summary>Avistamientos de actividad hostil en ruta.</summary>
        public const string RouteSightings = "log.routes.sightings";

        /// <summary>Veces que un puesto avanzado quedó sin ruta terrestre desde Base Central.</summary>
        public const string RouteIsolations = "log.routes.isolations";

        /// <summary>Vehículos dados de alta en el parque móvil (sin la dotación inicial; 0.0.27).</summary>
        public const string FleetAcquired = "log.fleet.acquired";

        /// <summary>Vehículos dados de baja y desguazados.</summary>
        public const string FleetDecommissioned = "log.fleet.decommissioned";

        /// <summary>Litros repostados por el parque móvil del depósito de Base Central.</summary>
        public const string FleetFuel = "log.fleet.fuel";

        /// <summary>Convoyes despachados (0.0.28).</summary>
        public const string ConvoysDispatched = "log.convoys.dispatched";

        /// <summary>Convoyes de regreso en Base Central.</summary>
        public const string ConvoysCompleted = "log.convoys.completed";

        /// <summary>Kilómetros recorridos por convoyes.</summary>
        public const string ConvoyKm = "log.convoys.km";

        /// <summary>Litros quemados por las unidades en convoy.</summary>
        public const string ConvoyFuel = "log.convoys.fuel";

        /// <summary>Cajas entregadas en los puestos avanzados.</summary>
        public const string DeliveredBoxes = "log.delivered.boxes";

        /// <summary>Litros de combustible entregados en los puestos avanzados.</summary>
        public const string DeliveredFuel = "log.delivered.fuel";

        /// <summary>Palés despaletizados en los puestos avanzados.</summary>
        public const string DeliveredPallets = "log.delivered.pallets";

        /// <summary>Lotes de repuestos entregados en los puestos avanzados (0.0.29).</summary>
        public const string DeliveredParts = "log.delivered.parts";

        /// <summary>Masa entregada en los puestos avanzados, en kg (0.0.29).</summary>
        public const string DeliveredKg = "log.delivered.kg";

        /// <summary>Emboscadas sufridas por los convoyes (0.0.30).</summary>
        public const string ConvoyAmbushes = "log.convoys.ambushes";

        /// <summary>Averías mecánicas de las unidades en convoy (0.0.30).</summary>
        public const string ConvoyBreakdowns = "log.convoys.breakdowns";

        /// <summary>Masa de carga perdida en emboscadas, en kg (0.0.30).</summary>
        public const string ConvoyLostKg = "log.convoys.lost.kg";

        /// <summary>Cajas de munición embarcadas en las dotaciones de escolta (0.0.31).</summary>
        public const string EscortRearmed = "log.escort.rearmed";

        /// <summary>Cajas de munición gastadas por las escoltas en contacto (0.0.31).</summary>
        public const string EscortBoxes = "log.escort.boxes";

        /// <summary>Emboscadas rechazadas por la escolta sin pérdida de carga (0.0.31).</summary>
        public const string EscortRepelled = "log.escort.repelled";

        /// <summary>Emboscadas contenidas por la escolta con pérdida reducida (0.0.31).</summary>
        public const string EscortContained = "log.escort.contained";

        /// <summary>Depósitos avanzados puestos en servicio (0.0.32).</summary>
        public const string DepotsBuilt = "log.depots.built";

        /// <summary>Litros repostados a las guarniciones de los depósitos avanzados.</summary>
        public const string DepotFuel = "log.depots.fuel";

        /// <summary>Carga recibida por tronco en los depósitos avanzados (kg).</summary>
        public const string DepotReceivedKg = "log.depots.received.kg";

        /// <summary>Carga despachada desde los depósitos avanzados (kg).</summary>
        public const string DepotShippedKg = "log.depots.shipped.kg";

        /// <summary>Unidades destacadas en depósitos avanzados por traslado.</summary>
        public const string UnitsStationed = "log.depots.stationed";

        /// <summary>Unidades replegadas a Base Central desde los depósitos avanzados.</summary>
        public const string UnitsWithdrawn = "log.depots.withdrawn";

        /// <summary>Cajas de suministro consumidas por los puestos avanzados (0.0.33).</summary>
        public const string OutpostBoxes = "log.outposts.boxes";

        /// <summary>Litros de combustible consumidos por los puestos avanzados.</summary>
        public const string OutpostFuel = "log.outposts.fuel";

        /// <summary>Demanda de sostenimiento desatendida por falta de existencias (unidades).</summary>
        public const string OutpostUnmet = "log.outposts.unmet";

        /// <summary>Convoyes despachados por órdenes permanentes de ruta.</summary>
        public const string OrdersDispatched = "log.orders.dispatched";

        /// <summary>Órdenes permanentes que quedan en espera estando vencidas (cada cambio de motivo).</summary>
        public const string OrdersHeld = "log.orders.held";
    }
}
