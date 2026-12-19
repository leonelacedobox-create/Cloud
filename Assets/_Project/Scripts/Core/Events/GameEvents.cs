using Retaguardia.Core.Timing;

namespace Retaguardia.Core.Events
{
    // Contratos de eventos compartidos. Viven en el núcleo para que ningún módulo de juego
    // tenga que referenciar a otro para reaccionar a lo que publica: Logística no conoce a
    // Combate, Combate no conoce a Industria; ambos conocen estos structs.
    // Los campos son claves estables (cadenas del catálogo), cantidades y ciclos.

    /// <summary>Severidad de alerta de sector (estado operativo).</summary>
    public enum AlertLevel
    {
        Green = 0,
        Amber = 1,
        Red = 2,
        Critical = 3,
        Fallen = 4,
    }

    /// <summary>Lote producido (manual o línea automática) e ingresado en una ubicación.</summary>
    public readonly struct ProductionCompleted
    {
        public ProductionCompleted(string sourceId, string itemKey, double amount, string locationId, bool manual)
        {
            SourceId = sourceId;
            ItemKey = itemKey;
            Amount = amount;
            LocationId = locationId;
            Manual = manual;
        }

        public string SourceId { get; }

        public string ItemKey { get; }

        public double Amount { get; }

        public string LocationId { get; }

        public bool Manual { get; }
    }

    /// <summary>Convoy despachado.</summary>
    public readonly struct ShipmentDispatched
    {
        public ShipmentDispatched(string convoyId, string fromId, string toId, double cargoKg, long etaTick)
        {
            ConvoyId = convoyId;
            FromId = fromId;
            ToId = toId;
            CargoKg = cargoKg;
            EtaTick = etaTick;
        }

        public string ConvoyId { get; }

        public string FromId { get; }

        public string ToId { get; }

        public double CargoKg { get; }

        public long EtaTick { get; }
    }

    /// <summary>Carga entregada en destino (total o parcial).</summary>
    public readonly struct ShipmentDelivered
    {
        public ShipmentDelivered(string convoyId, string toId, double cargoKg, double lostKg)
        {
            ConvoyId = convoyId;
            ToId = toId;
            CargoKg = cargoKg;
            LostKg = lostKg;
        }

        public string ConvoyId { get; }

        public string ToId { get; }

        public double CargoKg { get; }

        public double LostKg { get; }
    }

    /// <summary>Incidente en ruta (emboscada, bloqueo, avería) con pérdida de carga o vehículo.</summary>
    public readonly struct ShipmentIncident
    {
        public ShipmentIncident(string convoyId, string routeId, string cause, double lostKg, bool vehicleLost)
        {
            ConvoyId = convoyId;
            RouteId = routeId;
            Cause = cause;
            LostKg = lostKg;
            VehicleLost = vehicleLost;
        }

        public string ConvoyId { get; }

        public string RouteId { get; }

        public string Cause { get; }

        public double LostKg { get; }

        public bool VehicleLost { get; }
    }

    /// <summary>Resultado de un intervalo de combate en un sector.</summary>
    public readonly struct CombatImpact
    {
        public CombatImpact(string sectorId, double kills, double casualties, double roundsSpent, double fortificationDamage)
        {
            SectorId = sectorId;
            Kills = kills;
            Casualties = casualties;
            RoundsSpent = roundsSpent;
            FortificationDamage = fortificationDamage;
        }

        public string SectorId { get; }

        public double Kills { get; }

        public double Casualties { get; }

        public double RoundsSpent { get; }

        public double FortificationDamage { get; }
    }

    /// <summary>Cambio de estado de alerta de un sector (subida o bajada).</summary>
    public readonly struct SectorAlert
    {
        public SectorAlert(string sectorId, AlertLevel previous, AlertLevel current, string reason, double combatSecondsLeft)
        {
            SectorId = sectorId;
            Previous = previous;
            Current = current;
            Reason = reason;
            CombatSecondsLeft = combatSecondsLeft;
        }

        public string SectorId { get; }

        public AlertLevel Previous { get; }

        public AlertLevel Current { get; }

        public string Reason { get; }

        /// <summary>Segundos de simulación de combate que quedan con la reserva actual.</summary>
        public double CombatSecondsLeft { get; }

        public bool Escalating => Current > Previous;
    }

    /// <summary>Autorización concedida (función, receta, vehículo, sector...).</summary>
    public readonly struct UnlockGranted
    {
        public UnlockGranted(string unlockId, string name, string kind)
        {
            UnlockId = unlockId;
            Name = name;
            Kind = kind;
        }

        public string UnlockId { get; }

        public string Name { get; }

        public string Kind { get; }
    }

    /// <summary>Mejora adquirida.</summary>
    public readonly struct UpgradeCompleted
    {
        public UpgradeCompleted(string upgradeId, int level)
        {
            UpgradeId = upgradeId;
            Level = level;
        }

        public string UpgradeId { get; }

        public int Level { get; }
    }

    /// <summary>Ocupación de almacén que cruza un umbral (0.8 o 1.0), al alza o a la baja.</summary>
    public readonly struct StorageThresholdCrossed
    {
        public StorageThresholdCrossed(string locationId, string itemKey, double fill, double threshold, bool rising)
        {
            LocationId = locationId;
            ItemKey = itemKey;
            Fill = fill;
            Threshold = threshold;
            Rising = rising;
        }

        public string LocationId { get; }

        public string ItemKey { get; }

        public double Fill { get; }

        public double Threshold { get; }

        public bool Rising { get; }
    }

    /// <summary>Material perdido por falta de capacidad u otra causa.</summary>
    public readonly struct ResourceWasted
    {
        public ResourceWasted(string locationId, string itemKey, double amount, string cause)
        {
            LocationId = locationId;
            ItemKey = itemKey;
            Amount = amount;
            Cause = cause;
        }

        public string LocationId { get; }

        public string ItemKey { get; }

        public double Amount { get; }

        public string Cause { get; }
    }

    /// <summary>Transición del ciclo diario.</summary>
    public readonly struct DayPhaseChanged
    {
        public DayPhaseChanged(DayPhase phase, int day)
        {
            Phase = phase;
            Day = day;
        }

        public DayPhase Phase { get; }

        public int Day { get; }
    }
}
