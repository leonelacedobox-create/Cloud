using System;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Definitions
{
    /// <summary>
    /// Claves de estadística modificables. Familias por prefijo; una clave de catálogo debe
    /// pertenecer a una familia conocida y estar bien formada (minúsculas, dígitos, '.', '_').
    /// </summary>
    public static class StatKeys
    {
        public const string StoragePrefix = "storage.cap.";
        public const string ManualScrapYield = "manual.scrap.yield";
        public const string ManualSpeed = "manual.speed";
        public const string ManualPressYield = "manual.press.yield";
        public const string ManualQueue = "manual.queue";
        public const string IndustrySpeed = "ind.speed";
        public const string PressSpeed = "ind.press.speed";
        public const string PressYield = "ind.press.yield";
        public const string PackSpeed = "ind.pack.speed";
        public const string FoundrySpeed = "ind.foundry.speed";
        public const string FoundryYield = "ind.foundry.yield";
        public const string RefinerySpeed = "ind.refinery.speed";
        public const string RefineryYield = "ind.refinery.yield";
        public const string HeavySpeed = "ind.heavy.speed";
        public const string HeavyYield = "ind.heavy.yield";
        public const string HeavyReject = "ind.heavy.reject";
        public const string ExplosivesSpeed = "ind.explosives.speed";
        public const string ExplosivesYield = "ind.explosives.yield";
        public const string ExplosivesRisk = "ind.explosives.risk";
        public const string PowerFuel = "ind.power.fuel";
        public const string PowerShedding = "ind.power.shedding";
        public const string PowerRation = "ind.power.ration";
        public const string IndustryPowerUse = "ind.power.use";
        public const string IndustryWear = "ind.wear";
        public const string MaintenanceTime = "ind.maintenance.time";
        public const string BreakdownRisk = "ind.breakdown";

        /// <summary>Cadencia de las líneas de reciclaje de vainas (reformas de planta, 0.0.21).</summary>
        public const string RecyclingSpeed = "ind.recycling.speed";

        /// <summary>Sufijos de las estadísticas propias de un tipo de línea (prefijo en lines.json, 0.0.21).</summary>
        public const string LineSpeedSuffix = ".speed";
        public const string LineYieldSuffix = ".yield";
        public const string LinePowerSuffix = ".power";
        public const string LineWearSuffix = ".wear";
        public const string LineMachinesSuffix = ".machines";

        /// <summary>Rendimiento del recalibrado de vainas servidas (0.0.18).</summary>
        public const string RecyclingYield = "ind.recycling.yield";

        /// <summary>Vainas servidas por remesa del frente (0.0.18).</summary>
        public const string RecyclingReturn = "ind.recycling.return";
        public const string PowerOutput = "power.output";
        public const string PowerFuelUse = "power.fuel.use";
        /// <summary>Equipos de carga del muelle de expedición (base 1, 0.0.19).</summary>
        public const string DockCrews = "log.dock.crews";

        /// <summary>Cadencia del muelle de expedición (armado y paletizado, 0.0.19).</summary>
        public const string DockSpeed = "log.dock.speed";
        public const string LogisticsRisk = "log.risk";
        public const string LogisticsSpeed = "log.speed";

        /// <summary>Velocidad en pistas de tierra, sobre log.speed (multiplicador; 0.0.81: barro y hielo).</summary>
        public const string TrackSpeed = "log.speed.track";

        /// <summary>Vuelos del puente aéreo suspendidos mientras la suma aditiva es positiva (0.0.81: temporal).</summary>
        public const string AirGrounded = "log.air.grounded";

        /// <summary>Dispersión de los lanzamientos del puente aéreo (multiplicador sobre la carga perdida; 0.0.81).</summary>
        public const string AirScatter = "log.air.scatter";

        /// <summary>Probabilidad de avería mecánica de las unidades en ruta (0.0.30).</summary>
        public const string LogisticsBreakdown = "log.breakdown";

        /// <summary>Potencia de fuego de las escoltas de convoy (0.0.31).</summary>
        public const string EscortFirepower = "log.escort.fire";

        /// <summary>Consumo de sostenimiento de los puestos avanzados (base 1; 0.0.33).</summary>
        public const string OutpostUpkeep = "log.upkeep";

        /// <summary>Secciones de zapadores que despejan bloqueos de ruta (base 1; 0.0.26).</summary>
        public const string LogisticsEngineers = "log.engineers";

        /// <summary>Ritmo de las obras de vías (0.0.37).</summary>
        public const string RoadWorksSpeed = "log.works.speed";

        /// <summary>Equipos de recuperación del salvamento en ruta (base 1; 0.0.38).</summary>
        public const string SalvageTeams = "log.salvage.teams";

        /// <summary>Capacidad y ritmo de carga de los equipos de recuperación (0.0.38).</summary>
        public const string SalvageCapacity = "log.salvage.capacity";

        /// <summary>Probabilidad de localizar una trampa explosiva antes de que estalle (base 0.4; 0.0.38).</summary>
        public const string SalvageEod = "log.salvage.eod";

        /// <summary>Operadores de la red de radio de tránsito (base 1; 0.0.39).</summary>
        public const string RadioOperators = "log.radio.operators";

        /// <summary>Alcance de las estaciones y repetidores de la red de tránsito (multiplicador; 0.0.39).</summary>
        public const string RadioRange = "log.radio.range";

        /// <summary>Secciones de transmisiones que instalan y reparan repetidores (base 1; 0.0.39).</summary>
        public const string RadioCrews = "log.radio.crews";

        /// <summary>Reducción del contacto de un convoy avisado de la amenaza de su tramo (base 0.3; 0.0.39).</summary>
        public const string RadioWarning = "log.radio.warning";
        public const string LogisticsPayload = "log.payload";
        public const string LogisticsFuelUse = "log.fuel.use";
        public const string AirliftFuelUse = "log.air.fuel.use";

        /// <summary>Fuego antiaéreo sobre los puestos en los vuelos del puente aéreo (base 1; 0.0.34).</summary>
        public const string AirThreat = "log.air.threat";
        public const string FleetWear = "fleet.wear";

        /// <summary>Plazas del parque móvil: vehículos en servicio más altas en preparación (base 6; 0.0.27).</summary>
        public const string FleetCapacity = "fleet.capacity";

        /// <summary>Naves de preparación que montan altas de vehículos en paralelo (base 1; 0.0.27).</summary>
        public const string FleetBays = "fleet.bays";

        /// <summary>Caudal del surtidor de repostaje del parque móvil (0.0.27).</summary>
        public const string FleetPump = "fleet.pump";

        /// <summary>Fosos del taller del parque: vehículos en reparación a la vez (0.0.35).</summary>
        public const string FleetRepairBays = "fleet.repair.bays";

        /// <summary>Ritmo de reparación y revisión del taller del parque (0.0.35).</summary>
        public const string FleetRepairSpeed = "fleet.repair.speed";

        /// <summary>Consumo de gasóleo del parque móvil por kilómetro (0.0.22).</summary>
        public const string FleetFuel = "fleet.fuel";
        /// <summary>Presión hostil sobre el perímetro (multiplicador; 0.0.41).</summary>
        public const string CombatThreat = "combat.threat";

        /// <summary>Vigilancia de los accesos del perímetro (multiplicador; 0.0.41).</summary>
        public const string CombatWatch = "combat.watch";

        /// <summary>Secciones de zapadores adicionales en cada sector del perímetro (base 0; 0.0.41).</summary>
        public const string CombatEngineers = "combat.engineers";
        /// <summary>Eficacia del fuego propio en los contactos del perímetro (multiplicador; en servicio desde 0.0.65).</summary>
        public const string CombatDamage = "combat.damage";

        /// <summary>Gasto de munición de cada ráfaga (multiplicador; en servicio desde 0.0.65).</summary>
        public const string CombatAmmoUse = "combat.ammo.use";

        /// <summary>Ritmo de reparación y construcción de las posiciones del perímetro (multiplicador; 0.0.41).</summary>
        public const string FortificationRepair = "combat.fort.repair";

        /// <summary>Desgaste por intemperie de las posiciones del perímetro (multiplicador; 0.0.81).</summary>
        public const string FortificationDecay = "combat.fort.decay";

        public const string Morale = "personnel.morale";
        public const string CasualtyRecovery = "personnel.recovery";

        /// <summary>Reemplazos que el Alto Mando envía cada día a Base Central (base 4; 0.0.42).</summary>
        public const string Replacements = "personnel.replacements";

        /// <summary>Tope de la reserva de reemplazos en Base Central (base 40; 0.0.42).</summary>
        public const string ReplacementPool = "personnel.reserve";

        /// <summary>Bajas de la guarnición en los contactos (multiplicador; 0.0.42).</summary>
        public const string CombatCasualties = "combat.casualties";

        /// <summary>
        /// Parte de las bajas en combate que mueren (multiplicador de la parte de muertos; 0.0.51): los que
        /// salva la atención sanitaria quedan evacuados.
        /// </summary>
        public const string CombatLethality = "combat.lethality";

        /// <summary>Experiencia con la que se incorporan los reemplazos del Alto Mando (base 0; 0.0.43).</summary>
        public const string ReplacementTraining = "personnel.training";

        /// <summary>Cabos en cada remesa diaria de reemplazos (base 1; 0.0.43).</summary>
        public const string ReplacementNcos = "personnel.ncos";

        /// <summary>Horas de preaviso añadidas a cada pico de actividad y a cada horda (base 0; 0.0.44).</summary>
        public const string ThreatWarning = "combat.warning";
        public const string SalvageYield = "eco.salvage.yield";
        public const string ResearchSpeed = "research.speed";

        /// <summary>Analistas de la Sección Técnica de Investigación además de la plantilla (aditivo; 0.0.59).</summary>
        public const string ResearchAnalysts = "research.analysts";

        /// <summary>Velocidad de redacción de la Oficina de Doctrina (0.0.61).</summary>
        public const string DoctrineSpeed = "doctrine.speed";

        /// <summary>Oficiales de la Oficina de Doctrina además de la plantilla (aditivo; 0.0.61).</summary>
        public const string DoctrineOfficers = "doctrine.officers";

        /// <summary>Factor de la valoración de la campaña ante el Alto Mando (0.0.62, árbol de doctrina).</summary>
        public const string PrestigeValuation = "prestige.valuation";

        /// <summary>Plazas del cuadro de veteranos del frente además de las del catálogo (aditivo; 0.0.63).</summary>
        public const string CadreFront = "personnel.cadre.front";

        /// <summary>Plazas de maestros de retaguardia además de las del catálogo (aditivo; 0.0.63).</summary>
        public const string CadreRear = "personnel.cadre.rear";

        /// <summary>Raciones diarias sumadas al cupo del Alto Mando (base 0; 0.0.56).</summary>
        public const string RearAllotment = "personnel.rear.allotment";

        /// <summary>Moral que suman las disposiciones del mando solo a las escuadras del frente (aditivo, 0.0.65).</summary>
        public const string MoraleFront = "personnel.morale.front";

        /// <summary>Moral que suman las disposiciones del mando solo a la retaguardia (aditivo, 0.0.65).</summary>
        public const string MoraleRear = "personnel.morale.rear";

        /// <summary>Plazas de orden ejecutiva simultánea del Gabinete del Mando (aditivo, 0.0.65).</summary>
        public const string ExecutiveSlots = "command.orders.slots";

        /// <summary>Factor del enfriamiento de las órdenes ejecutivas (porcentaje; −0,1 = 10 % más corto, 0.0.65).</summary>
        public const string ExecutiveCooldown = "command.orders.cooldown";

        /// <summary>Equipos de reconocimiento sobre la plantilla de la Sección de Reconocimiento (aditivo, 0.0.67).</summary>
        public const string ReconTeams = "combat.recon.teams";

        /// <summary>Jornadas de adelanto de las fases de la amenaza sobre su calendario (aditivo, entero; 0.0.95: escenario).</summary>
        public const string ThreatLead = "combat.threat.lead";

        /// <summary>Factor del apoyo de la reserva del Alto Mando en el plan de apertura (porcentaje; −0,25 = un cuarto menos; 0.0.95).</summary>
        public const string OpeningSupport = "command.opening.support";

        private static readonly string[] Families =
        {
            "storage.", "manual.", "ind.", "power.", "log.", "fleet.", "combat.", "sector.", "personnel.",
            "research.", "doctrine.", "eco.", "prestige.", "command.",
        };

        /// <summary>Intensidad de consumo de un sector (multiplicador sobre su sostenimiento; 0.0.41).</summary>
        public static string SectorUpkeep(string sectorId) => "sector.upkeep." + sectorId;

        /// <summary>Horas de preaviso de horda sobre un sector, aditivas (0.0.67: información de la Sección de Reconocimiento).</summary>
        public static string SectorWarning(string sectorId) => "combat.warning." + sectorId;

        /// <summary>Vigilancia de los accesos de un sector, multiplicativa (0.0.67: información de la Sección de Reconocimiento).</summary>
        public static string SectorWatch(string sectorId) => "combat.watch." + sectorId;

        /// <summary>
        /// Capacidad de almacenamiento de una familia ("storage.cap.bulk"). Las claves de las familias
        /// declaradas se componen una sola vez (0.0.96): la economía las pide para cada artículo del
        /// catálogo al cambiar los modificadores.
        /// </summary>
        public static string StorageCapacity(StorageClass storageClass)
        {
            int i = (int)storageClass;
            return i >= 0 && i < StorageCapacityKeys.Length && StorageCapacityKeys[i] != null ? StorageCapacityKeys[i] : ComposeStorageCapacity(storageClass);
        }

        private static readonly string[] StorageCapacityKeys = BuildStorageCapacityKeys();

        private static string ComposeStorageCapacity(StorageClass storageClass) => StoragePrefix + storageClass.ToString().ToLowerInvariant();

        private static string[] BuildStorageCapacityKeys()
        {
            Array values = Enum.GetValues(typeof(StorageClass));
            int max = -1;
            foreach (object v in values) max = Math.Max(max, (int)v);
            var keys = new string[max + 1];
            foreach (object v in values)
            {
                if ((int)v >= 0) keys[(int)v] = ComposeStorageCapacity((StorageClass)v);
            }

            return keys;
        }

        public static bool IsKnown(string stat)
        {
            if (string.IsNullOrEmpty(stat) || stat.Length > 96) return false;
            for (int i = 0; i < stat.Length; i++)
            {
                char c = stat[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '_';
                if (!ok) return false;
            }

            if (stat.EndsWith(".", StringComparison.Ordinal) || stat.Contains("..")) return false;
            for (int i = 0; i < Families.Length; i++)
            {
                if (stat.StartsWith(Families[i], StringComparison.Ordinal) && stat.Length > Families[i].Length) return true;
            }

            return false;
        }
    }
}
