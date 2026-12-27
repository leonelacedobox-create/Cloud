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
    }
}
