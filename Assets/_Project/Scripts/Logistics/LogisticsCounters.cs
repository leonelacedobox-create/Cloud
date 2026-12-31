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

        /// <summary>Convoyes siniestrados: los que pierden carga en ruta por primera vez en su servicio (0.0.80).</summary>
        public const string ConvoysHit = "log.convoys.hit";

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

        /// <summary>Vuelos del puente aéreo despachados (0.0.34).</summary>
        public const string AirSorties = "log.air.sorties";

        /// <summary>Kilogramos de carga entregados por el puente aéreo (aterrizada o recuperada del lanzamiento).</summary>
        public const string AirDeliveredKg = "log.air.kg";

        /// <summary>Posiciones de carga lanzadas en paracaídas.</summary>
        public const string AirDropped = "log.air.dropped";

        /// <summary>Posiciones de carga lanzadas que se dispersan fuera del alcance de la guarnición.</summary>
        public const string AirScattered = "log.air.scattered";

        /// <summary>Vuelos alcanzados por fuego antiaéreo.</summary>
        public const string AirHits = "log.air.hits";

        /// <summary>Aterrizajes abortados por fuego antiaéreo.</summary>
        public const string AirAborted = "log.air.aborted";

        /// <summary>Helicópteros derribados.</summary>
        public const string AirLost = "log.air.lost";

        /// <summary>Litros de combustible consumidos en vuelo.</summary>
        public const string AirFuel = "log.air.fuel";

        /// <summary>Trabajos terminados en el taller del parque (0.0.35).</summary>
        public const string RepairJobs = "log.repair.jobs";

        /// <summary>Reparaciones de chasis terminadas.</summary>
        public const string RepairRepairs = "log.repair.repairs";

        /// <summary>Revisiones periódicas terminadas.</summary>
        public const string RepairServices = "log.repair.services";

        /// <summary>Chasis recuperado en el taller (suma de fracciones).</summary>
        public const string RepairRestored = "log.repair.restored";

        /// <summary>Incidencias situadas en el plano de operaciones (0.0.36).</summary>
        public const string MapIncidents = "log.map.incidents";

        /// <summary>Obras de vías terminadas (0.0.37).</summary>
        public const string WorksCompleted = "log.works.completed";

        /// <summary>Vías secundarias abiertas al tráfico (0.0.37).</summary>
        public const string WorksOpened = "log.works.opened";

        /// <summary>Ataques contra obras de vías en curso (0.0.37).</summary>
        public const string WorksAttacks = "log.works.attacks";

        /// <summary>Restos registrados en las rutas (0.0.38).</summary>
        public const string SalvageSites = "log.salvage.sites";

        /// <summary>Salidas de los equipos de recuperación terminadas en Base Central.</summary>
        public const string SalvageMissions = "log.salvage.missions";

        /// <summary>Kilogramos recuperados y entregados en Base Central.</summary>
        public const string SalvageKg = "log.salvage.kg";

        /// <summary>Kilogramos perdidos por saqueo de los restos.</summary>
        public const string SalvageLootedKg = "log.salvage.looted";

        /// <summary>Trampas explosivas que estallan sobre un equipo de recuperación.</summary>
        public const string SalvageTraps = "log.salvage.traps";

        /// <summary>Trampas explosivas localizadas y desactivadas.</summary>
        public const string SalvageDefused = "log.salvage.defused";

        /// <summary>Ataques contra equipos de recuperación.</summary>
        public const string SalvageAttacks = "log.salvage.attacks";

        /// <summary>Obstáculos hallados en el reconocimiento de obras (0.0.37).</summary>
        public const string WorksFindings = "log.works.findings";

        /// <summary>Partes de las unidades cursados por la red de tránsito (0.0.39).</summary>
        public const string RadioReports = "log.radio.reports";

        /// <summary>Partes cursados con retraso tras recuperar el enlace (0.0.39).</summary>
        public const string RadioDeferred = "log.radio.deferred";

        /// <summary>Avisos de amenaza recibidos por las unidades (0.0.39).</summary>
        public const string RadioWarnings = "log.radio.warnings";

        /// <summary>Partes de posición descartados por saturación de la red (0.0.39).</summary>
        public const string RadioDropped = "log.radio.dropped";

        /// <summary>Alarmas por falta de noticias de una unidad (0.0.39).</summary>
        public const string RadioNoNews = "log.radio.nonews";

        /// <summary>Repetidores de campaña instalados (0.0.39).</summary>
        public const string RadioRelays = "log.radio.relays";

        /// <summary>Caídas de repetidores (0.0.39).</summary>
        public const string RadioOutages = "log.radio.outages";

        /// <summary>Partes logísticos emitidos (diarios e inmediatos, 0.0.40).</summary>
        public const string ChainReports = "log.chain.reports";

        /// <summary>Cambios del estado logístico.</summary>
        public const string ChainAlerts = "log.chain.alerts";

        /// <summary>Minutos de cadena en ROJO.</summary>
        public const string ChainRedMinutes = "log.chain.red";

        /// <summary>Minutos de cadena en ÁMBAR.</summary>
        public const string ChainAmberMinutes = "log.chain.amber";

        /// <summary>Órdenes permanentes dadas de alta por la Jefatura de Logística.</summary>
        public const string StaffOrders = "log.staff.orders";

        /// <summary>Ajustes de órdenes permanentes de la Jefatura.</summary>
        public const string StaffAdjustments = "log.staff.adjust";

        /// <summary>Cambios de política (escolta, puente aéreo, salvamento, taller) de la Jefatura.</summary>
        public const string StaffPolicies = "log.staff.policies";

        /// <summary>Altas de vehículos ordenadas por la Jefatura.</summary>
        public const string StaffVehicles = "log.staff.vehicles";

        /// <summary>Convoyes urgentes despachados desde el monitor del frente (0.0.52).</summary>
        public const string UrgentConvoys = "log.urgent.convoys";

        /// <summary>Vuelos urgentes despachados desde el monitor del frente (0.0.52).</summary>
        public const string UrgentFlights = "log.urgent.flights";
    }
}
