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
    }
}
