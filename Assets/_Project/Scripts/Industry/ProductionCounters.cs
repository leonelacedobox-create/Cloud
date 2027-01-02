namespace Retaguardia.Industry
{
    /// <summary>Claves de contadores de campaña de producción (condiciones, estadísticas, informes).</summary>
    public static class ProductionCounters
    {
        public const string ManualCycles = "prod.cycles.manual";
        public const string Rounds = "prod.rounds";
        public const string Boxes = "prod.boxes";
        public const string ScrapCollected = "prod.scrap.collected";
        public const string Wasted = "prod.wasted";
        public const string PlansOrdered = "prod.plans";
        public const string AutoCycles = "prod.cycles.auto";
        public const string LinesBuilt = "ind.lines.built";
        public const string MachinesInstalled = "ind.machines";
        public const string LineRetools = "ind.retools";
        public const string LineStalls = "ind.line.stalls";
        public const string Rejected = "prod.rejected";

        /// <summary>Cohetes AT y granadas de mortero fabricados (autoriza la carga de 81 mm).</summary>
        public const string Ordnance = "prod.ordnance";

        /// <summary>Accidentes en líneas con riesgo.</summary>
        public const string Incidents = "ind.incidents";

        /// <summary>Máquinas destruidas en accidentes.</summary>
        public const string MachinesLost = "ind.machines.lost";

        /// <summary>Grupos electrógenos instalados.</summary>
        public const string GeneratorsBuilt = "ind.generators";

        /// <summary>Aperturas del disyuntor general por sobrecarga.</summary>
        public const string PowerTrips = "ind.power.trips";

        /// <summary>Litros de gasóleo quemados por los grupos.</summary>
        public const string FuelBurned = "ind.power.fuel.burned";

        /// <summary>Cupos de combustible del Alto Mando recibidos.</summary>
        public const string FuelRations = "ind.power.rations";

        /// <summary>Averías de maquinaria en líneas automáticas.</summary>
        public const string Breakdowns = "ind.breakdowns";

        /// <summary>Mantenimientos preventivos completados.</summary>
        public const string Maintenances = "ind.maintenances";

        /// <summary>Repuestos consumidos en mantenimiento y reparación.</summary>
        public const string PartsUsed = "ind.parts.used";

        /// <summary>Cambios de utillaje ordenados por las colas de fabricación.</summary>
        public const string QueueSwitches = "ind.queue.switches";

        /// <summary>Lotes de fabricación cumplidos.</summary>
        public const string QueueLots = "ind.queue.lots";

        /// <summary>Remesas de vainas servidas recibidas del frente.</summary>
        public const string Remesas = "ind.recycling.remesas";

        /// <summary>Remesas retenidas en el frente por orden de Base Central.</summary>
        public const string RemesasWithheld = "ind.recycling.withheld";

        /// <summary>Vainas servidas que entraron en el patio de acopio (remesas y rechazos de banco).</summary>
        public const string SpentReceived = "ind.recycling.received";

        /// <summary>Vainas servidas perdidas por falta de espacio.</summary>
        public const string SpentLost = "ind.recycling.lost";

        /// <summary>Vainas recalibradas devueltas a la cadena.</summary>
        public const string Reconditioned = "ind.recycling.reconditioned";

        /// <summary>Kilos de latón recuperados (vaina recalibrada o fundida) que no salen de fundición.</summary>
        public const string BrassRecovered = "ind.recycling.brass";

        /// <summary>Hitos de planta alcanzados (0.0.21).</summary>
        public const string PlantMilestones = "ind.plant.milestones";

        /// <summary>Reformas de planta concluidas (0.0.21).</summary>
        public const string PlantReforms = "ind.plant.reforms";

        /// <summary>Litros de gasóleo consumidos por el parque móvil (0.0.22).</summary>
        public const string FleetFuel = "ind.fuel.fleet";

        /// <summary>Salidas del parque móvil canceladas por falta de gasóleo (0.0.22).</summary>
        public const string DutiesMissed = "ind.fuel.missed";

        /// <summary>Litros del cupo de gasóleo del Alto Mando recibidos (0.0.22).</summary>
        public const string RationLiters = "ind.fuel.ration";

        /// <summary>Revisiones y reparaciones abiertas por el taller (0.0.23).</summary>
        public const string ServiceOrders = "ind.service.orders";

        /// <summary>Revisiones y reparaciones terminadas.</summary>
        public const string ServicesDone = "ind.service.done";

        /// <summary>Activos que han llegado a la revisión vencida.</summary>
        public const string ServiceOverdue = "ind.service.overdue";

        /// <summary>Averías graves por falta de revisión.</summary>
        public const string ServiceBreakdowns = "ind.service.breakdowns";

        /// <summary>Partes de cuello de botella emitidos por la oficina técnica (0.0.24).</summary>
        public const string DiagnosisAlerts = "ind.diag.alerts";

        /// <summary>Cuellos de botella notificados y resueltos.</summary>
        public const string DiagnosisResolved = "ind.diag.resolved";

        /// <summary>Recomendaciones del diagnóstico ejecutadas por orden del mando.</summary>
        public const string DiagnosisRemedies = "ind.diag.remedies";

        /// <summary>Órdenes sin obra dadas por la dirección de producción por delegación (0.0.25).</summary>
        public const string DirectorateOrders = "ind.dir.orders";

        /// <summary>Obras ordenadas por la dirección de producción (con o sin acopio).</summary>
        public const string DirectorateWorks = "ind.dir.works";

        /// <summary>Acopios de material abiertos por la dirección de producción.</summary>
        public const string DirectorateAcopios = "ind.dir.acopios";

        /// <summary>Topes de equilibrio fijados o reajustados por la dirección de producción.</summary>
        public const string DirectorateTargets = "ind.dir.targets";

        /// <summary>Cuadrillas mandadas por la dirección a fabricar repuestos para la reserva (0.0.95).</summary>
        public const string DirectorateCrews = "ind.dir.crews";
    }
}
