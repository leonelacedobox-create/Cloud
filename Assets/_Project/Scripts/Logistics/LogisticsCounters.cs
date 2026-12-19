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
    }
}
