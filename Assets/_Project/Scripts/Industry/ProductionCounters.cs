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
    }
}
