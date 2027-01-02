using System.Collections.Generic;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de arma que dispara un calibre; determina el tipo de escuadra que lo consume.</summary>
    public enum WeaponClass
    {
        Sidearm = 0,
        Rifle = 1,
        MachineGun = 2,
        HeavyMachineGun = 3,
        AntiTank = 4,
        Mortar = 5,
    }

    /// <summary>Calibre: cartucho suelto, caja de suministro y balística frente a amenazas.</summary>
    public sealed class CaliberDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        /// <summary>Denominación corta para tablas y radio ("7.62").</summary>
        public string ShortName { get; internal set; }

        public WeaponClass WeaponClass { get; internal set; }

        public ItemId RoundItem { get; internal set; }

        public ItemId BoxItem { get; internal set; }

        public int RoundsPerBox { get; internal set; }

        /// <summary>Vaina servida que deja cada disparo (0.0.18); sin valor en munición sin vaina recuperable.</summary>
        public ItemId SpentItem { get; internal set; }

        public bool HasSpent { get; internal set; }

        /// <summary>Vainas servidas por remesa de 8 h del frente (base, antes de intensidad y obras).</summary>
        public double Remesa { get; internal set; }

        /// <summary>Daño medio por disparo efectivo contra un infectado estándar (1 = abate uno).</summary>
        public double DamagePerRound { get; internal set; }

        /// <summary>Capacidad de perforar blindaje biológico (0–1): eficacia contra acorazadas.</summary>
        public double Penetration { get; internal set; }

        /// <summary>
        /// Radio de efecto: infectados que bate cada ráfaga, cohete o granada contra una masa (0.0.91; 1 = puntual).
        /// Contra grupos dispersos cada infectado pide su ráfaga.
        /// </summary>
        public double AreaFactor { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        public override string ToString() => Id;
    }

    public enum VehicleRole
    {
        Light = 0,
        Medium = 1,
        Armored = 2,
        Tanker = 3,
        Air = 4,

        /// <summary>Vehículo de escolta armado, sin carga (0.0.31).</summary>
        Escort = 5,
    }

    public enum CargoRestriction
    {
        General = 0,
        LiquidOnly = 1,

        /// <summary>No lleva carga: escolta (0.0.31).</summary>
        None = 2,
    }

    /// <summary>
    /// Armamento de escolta de un tipo de vehículo (0.0.31): potencia de fuego frente a una
    /// emboscada y dotación de munición en cajas de un calibre de Base Central.
    /// </summary>
    public sealed class EscortProfile
    {
        /// <summary>Potencia de fuego con la dotación completa (1 = vehículo de escolta de referencia).</summary>
        public double Firepower { get; internal set; }

        /// <summary>Caja de munición de la dotación (artículo de suministro).</summary>
        public ItemId Ammo { get; internal set; }

        /// <summary>Cajas a bordo con la dotación completa.</summary>
        public int Loadout { get; internal set; }

        /// <summary>Cajas que gasta en un contacto de intensidad 1.</summary>
        public double BoxesPerContact { get; internal set; }
    }

    /// <summary>Vehículo de la flota logística.</summary>
    public sealed class VehicleDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        /// <summary>Código de tipo para el indicativo de cada unidad (tres letras: LIG, TTE…; 0.0.27).</summary>
        public string Code { get; internal set; }

        public VehicleRole Role { get; internal set; }

        public double PayloadKg { get; internal set; }

        /// <summary>Posiciones de carga (palés o bultos mayores).</summary>
        public int CargoSlots { get; internal set; }

        public double SpeedKmh { get; internal set; }

        /// <summary>Consumo en litros cada 100 km a plena carga.</summary>
        public double FuelPer100Km { get; internal set; }

        public double TankLiters { get; internal set; }

        /// <summary>Protección frente a emboscada (0–0.9): fracción de daño y pérdida absorbida.</summary>
        public double Armor { get; internal set; }

        public int Crew { get; internal set; }

        /// <summary>Desgaste mecánico (fracción de integridad, 0–1) cada 100 km.</summary>
        public double WearPer100Km { get; internal set; }

        public CargoRestriction Cargo { get; internal set; }

        public bool Airborne { get; internal set; }

        /// <summary>Armamento de escolta (null si el tipo no combate; 0.0.31).</summary>
        public EscortProfile Escort { get; internal set; }

        /// <summary>Vehículo de escolta sin carga: el centro de convoyes lo agrega a los convoyes de riesgo.</summary>
        public bool EscortOnly => Escort != null && Cargo == CargoRestriction.None;

        public ItemBundle Cost { get; internal set; }

        /// <summary>Horas de campaña de montaje en taller.</summary>
        public double BuildHours { get; internal set; }

        /// <summary>Se puede dar de alta en el parque móvil sin autorización propia del tipo.</summary>
        public bool AvailableAtStart { get; internal set; }

        /// <summary>Unidades que recibe el parque móvil como dotación inicial al constituirse (0.0.27).</summary>
        public int Issue { get; internal set; }

        /// <summary>Autorización que habilita el alta del tipo (vacía si <see cref="AvailableAtStart"/>; 0.0.27).</summary>
        public string Unlock { get; internal set; }

        /// <summary>Kilómetros entre revisiones de taller (0 = sin revisión obligatoria).</summary>
        public double ServiceKm { get; internal set; }

        /// <summary>Material consumido en cada revisión (repuestos, rodamientos, filtros).</summary>
        public ItemBundle ServiceCost { get; internal set; }

        public bool NeedsService => ServiceKm > 0;

        /// <summary>Horas de foso de una revisión periódica en el taller del parque (0.0.35).</summary>
        public double ServiceHours { get; internal set; }

        /// <summary>Horas de foso para reparar el chasis de cero a entero; proporcional al daño (0.0.35).</summary>
        public double RepairHours { get; internal set; }

        /// <summary>Material de una reparación de chasis completa; proporcional al daño (0.0.35).</summary>
        public ItemBundle RepairCost { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        public override string ToString() => Id;
    }

    public enum SectorTerrain
    {
        Urban = 0,
        Industrial = 1,
        Open = 2,
        Rail = 3,
        Airfield = 4,
        River = 5,
    }

    /// <summary>Zona de toma de helicópteros del puesto avanzado de un sector (0.0.34).</summary>
    public enum LandingZone
    {
        /// <summary>Sin zona de toma: solo lanzamiento en paracaídas.</summary>
        None = 0,

        /// <summary>Zona improvisada: descarga más lenta y más expuesta.</summary>
        Field = 1,

        /// <summary>Helipuerto o pista preparada.</summary>
        Helipad = 2,
    }

    /// <summary>Sector del frente que la retaguardia debe abastecer.</summary>
    public sealed class SectorDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        /// <summary>Indicativo corto de radio ("PN").</summary>
        public string Callsign { get; internal set; }

        public SectorTerrain Terrain { get; internal set; }

        /// <summary>Multiplicador de presión enemiga respecto al sector de referencia.</summary>
        public double ThreatLevel { get; internal set; }

        /// <summary>Integridad máxima de fortificación (puntos).</summary>
        public double FortificationMax { get; internal set; }

        /// <summary>Distancia por carretera desde Base Central, en km.</summary>
        public double DistanceKm { get; internal set; }

        public bool StartsHeld { get; internal set; }

        /// <summary>
        /// Bonificación estratégica mientras el sector se mantenga, a plena bonificación (0.0.51: se aplica
        /// escalada por el grado de sostenimiento, el estado y la explotación del sector).
        /// </summary>
        public IReadOnlyList<StatModifier> HeldBonus { get; internal set; }

        /// <summary>Producción por hora que el sector sostenido entrega a Base Central a plena bonificación (0.0.51).</summary>
        public ItemBundle HeldOutput { get; internal set; } = ItemBundle.Empty;

        /// <summary>
        /// Consumo de sostenimiento del puesto avanzado por día (0.0.33): cajas de suministro,
        /// combustible y repuestos que la guarnición gasta aunque no haya combate.
        /// </summary>
        public ItemBundle Upkeep { get; internal set; } = ItemBundle.Empty;

        /// <summary>Zona de toma del puesto avanzado para el puente aéreo (0.0.34).</summary>
        public LandingZone Landing { get; internal set; }

        /// <summary>
        /// Probabilidad de fuego antiaéreo sobre el puesto por vuelo de aterrizaje de día (0.0.34),
        /// antes de los factores de modo, zona de toma, fase del día y estadísticas.
        /// </summary>
        public double AirThreat { get; internal set; }

        /// <summary>Fracción de la carga lanzada en paracaídas que recupera la guarnición de día (0.0.34).</summary>
        public double DropAccuracy { get; internal set; } = 1;

        public string BonusText { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        public override string ToString() => Id;
    }

    public enum UpgradeCategory
    {
        Storage = 0,
        Production = 1,
        Power = 2,
        Logistics = 3,
        Defense = 4,
        Command = 5,
    }

    public readonly struct UpgradeRequirement
    {
        public UpgradeRequirement(string upgradeId, int level)
        {
            UpgradeId = upgradeId;
            Level = level;
        }

        public string UpgradeId { get; }

        public int Level { get; }
    }

    /// <summary>Mejora con niveles, coste creciente y efectos por nivel.</summary>
    public sealed class UpgradeDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        public UpgradeCategory Category { get; internal set; }

        public int MaxLevel { get; internal set; }

        /// <summary>Coste del nivel 1.</summary>
        public ItemBundle BaseCost { get; internal set; }

        /// <summary>Factor de crecimiento del coste por nivel adquirido.</summary>
        public double CostGrowth { get; internal set; }

        /// <summary>Efectos de UN nivel; se escalan por el nivel actual.</summary>
        public IReadOnlyList<StatModifier> EffectsPerLevel { get; internal set; }

        public IReadOnlyList<UpgradeRequirement> Requires { get; internal set; }

        /// <summary>Autorización necesaria para ofertar la mejora (null = siempre disponible).</summary>
        public string RequiredUnlock { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        /// <summary>Coste para pasar de <paramref name="currentLevel"/> a currentLevel + 1.</summary>
        public ItemBundle CostForNextLevel(int currentLevel)
        {
            return BaseCost.Scale(System.Math.Pow(CostGrowth, currentLevel));
        }

        public override string ToString() => Id;
    }
}
