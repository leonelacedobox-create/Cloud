namespace Retaguardia.Combat
{
    /// <summary>Claves de contadores de campaña de Combate.</summary>
    public static class CombatCounters
    {
        /// <summary>Contactos con grupos hostiles en los accesos del perímetro (0.0.41).</summary>
        public const string Contacts = "cmb.contacts";

        /// <summary>Contactos a corta distancia: el grupo llega a las posiciones sin ser detectado.</summary>
        public const string CloseContacts = "cmb.contacts.close";

        /// <summary>Infectados abatidos en los accesos del perímetro.</summary>
        public const string Infected = "cmb.infected";

        /// <summary>Puntos de integridad perdidos por las posiciones del perímetro.</summary>
        public const string Wear = "cmb.wear";

        /// <summary>Puntos de integridad repuestos por los zapadores de los sectores.</summary>
        public const string Repaired = "cmb.repaired";

        /// <summary>Posiciones construidas por orden del mando.</summary>
        public const string PositionsBuilt = "cmb.positions.built";

        /// <summary>Posiciones inutilizadas (integridad a cero).</summary>
        public const string PositionsDisabled = "cmb.positions.disabled";

        /// <summary>Partes de situación del perímetro emitidos.</summary>
        public const string Sitreps = "cmb.sitreps";

        /// <summary>Muertos de la guarnición del perímetro (0.0.42).</summary>
        public const string Killed = "cmb.kia";

        /// <summary>Heridos leves de la guarnición, que vuelven al recibir el alta.</summary>
        public const string Wounded = "cmb.wia";

        /// <summary>Heridos graves evacuados a retaguardia.</summary>
        public const string Evacuated = "cmb.evac";

        /// <summary>Reemplazos recibidos del Alto Mando en Base Central.</summary>
        public const string Replacements = "cmb.replacements";

        /// <summary>Hombres enviados de la reserva a cubrir bajas.</summary>
        public const string Dispatched = "cmb.replacements.sent";

        /// <summary>Escuadras formadas en Base Central por orden del mando.</summary>
        public const string SquadsFormed = "cmb.squads.formed";

        /// <summary>Ascensos en campaña (0.0.43).</summary>
        public const string Promotions = "cmb.promotions";

        /// <summary>Hombres que asumieron el mando de su escuadra al caer su jefe (0.0.43).</summary>
        public const string Successions = "cmb.successions";

        /// <summary>Picos de actividad sobre un sector (0.0.44).</summary>
        public const string Peaks = "cmb.peaks";

        /// <summary>Hordas nocturnas rechazadas (0.0.44).</summary>
        public const string Hordes = "cmb.hordes";

        /// <summary>Oleadas de horda lanzadas sobre el perímetro (0.0.44).</summary>
        public const string Waves = "cmb.waves";

        /// <summary>Cambios de estado de los sectores (0.0.46).</summary>
        public const string StatusChanges = "cmb.status.changes";

        /// <summary>Sectores caídos (0.0.46).</summary>
        public const string SectorFalls = "cmb.sector.falls";

        /// <summary>Puntos de control del interior perdidos por infiltraciones (0.0.46).</summary>
        public const string ControlLost = "cmb.control.lost";

        /// <summary>Operaciones de recaptura ordenadas (0.0.47).</summary>
        public const string RecapturesOrdered = "cmb.recapture.ordered";

        /// <summary>Sectores recuperados por asalto (0.0.47).</summary>
        public const string SectorsRecaptured = "cmb.recapture.won";

        /// <summary>Asaltos de recaptura rechazados (0.0.47).</summary>
        public const string RecapturesRepulsed = "cmb.recapture.repulsed";

        /// <summary>Infectados batidos en los asaltos de recaptura (0.0.47).</summary>
        public const string InfectedCleared = "cmb.recapture.cleared";

        /// <summary>Partes de empeoramiento del tiempo restante de combate (0.0.48).</summary>
        public const string EnduranceAlerts = "cmb.endurance.alerts";

        /// <summary>Sectores que entran en tiempo restante crítico o agotándose (0.0.48).</summary>
        public const string EnduranceCritical = "cmb.endurance.critical";

        /// <summary>Alertas de frente abiertas (0.0.92).</summary>
        public const string AlertsRaised = "cmb.alerts.raised";

        /// <summary>Alertas de frente que llegan a FLASH al abrirse, agravarse o elevarse por falta de acuse (0.0.92).</summary>
        public const string AlertsFlash = "cmb.alerts.flash";

        /// <summary>Misiones de fuego ordenadas (0.0.49).</summary>
        public const string FireMissions = "cmb.fires.missions";

        /// <summary>Granadas tiradas en misiones de fuego (0.0.49).</summary>
        public const string FireRounds = "cmb.fires.rounds";

        /// <summary>Infectados batidos por las misiones de fuego antes de alcanzar los accesos (0.0.49).</summary>
        public const string FireShelled = "cmb.fires.shelled";

        /// <summary>Relevos en el puesto completados (0.0.50).</summary>
        public const string Reliefs = "cmb.fatigue.reliefs";

        /// <summary>Hombres caídos por agotamiento (0.0.50).</summary>
        public const string Collapses = "cmb.fatigue.collapses";

        /// <summary>Evacuaciones de sector ordenadas (0.0.54).</summary>
        public const string EvacuationsOrdered = "cmb.evacuation.ordered";

        /// <summary>Hombres replegados por escalones de evacuación (0.0.54).</summary>
        public const string EvacuatedMen = "cmb.evacuation.men";

        /// <summary>Kilos sacados de los depósitos de los sectores a Base Central (0.0.54).</summary>
        public const string EvacuatedKg = "cmb.evacuation.kg";

        /// <summary>Sectores cedidos tras su evacuación total (0.0.54).</summary>
        public const string SectorsCeded = "cmb.evacuation.ceded";

        /// <summary>Medidas tomadas por la Jefatura de Operaciones con competencia delegada (0.0.55).</summary>
        public const string OperationsMeasures = "cmb.operations.measures";

        /// <summary>Propuestas de la Jefatura de Operaciones al mando (0.0.55).</summary>
        public const string OperationsProposals = "cmb.operations.proposals";

        /// <summary>Propuestas aprobadas y cursadas (0.0.55).</summary>
        public const string OperationsApproved = "cmb.operations.approved";

        /// <summary>Partes diarios e inmediatos de operaciones (0.0.55).</summary>
        public const string OperationsReports = "cmb.operations.reports";

        /// <summary>Cambios de la valoración del frente (0.0.55).</summary>
        public const string AssessmentChanges = "cmb.operations.assessment";
    }
}
