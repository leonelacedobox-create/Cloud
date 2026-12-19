using System.Globalization;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Presentation
{
    /// <summary>Nombres legibles de estadísticas modificables.</summary>
    public static class StatLabels
    {
        public static string NameOf(string stat)
        {
            switch (stat)
            {
                case "storage.cap.bulk": return "CAPACIDAD A GRANEL";
                case "storage.cap.liquid": return "CAPACIDAD DE LÍQUIDOS";
                case "storage.cap.munitions": return "CAPACIDAD DE POLVORÍN";
                case "storage.cap.crate": return "CAPACIDAD DE PAÑOL";
                case "storage.cap.archive": return "CAPACIDAD DE ARCHIVO";
                case "storage.cap.dock": return "POSICIONES DE MUELLE";
                case "log.dock.crews": return "EQUIPOS DE MUELLE";
                case "log.dock.speed": return "CADENCIA DE MUELLE";
                case "manual.scrap.yield": return "RENDIMIENTO DE RECUPERACIÓN";
                case "manual.speed": return "CADENCIA MANUAL";
                case "manual.press.yield": return "RENDIMIENTO DE PRENSA MANUAL";
                case "manual.queue": return "COLA DE PUESTO MANUAL";
                case "ind.speed": return "CADENCIA INDUSTRIAL";
                case "ind.power.use": return "CONSUMO ELÉCTRICO";
                case "ind.wear": return "DESGASTE DE MAQUINARIA";
                case "ind.maintenance.time": return "TIEMPO DE MANTENIMIENTO";
                case "ind.breakdown": return "RIESGO DE AVERÍA";
                case "ind.recycling.yield": return "RENDIMIENTO DE RECALIBRADO";
                case "ind.recycling.return": return "VAINAS POR REMESA";
                case "ind.power.fuel": return "CONSUMO DE GASÓLEO";
                case "ind.power.shedding": return "DESLASTRE AUTOMÁTICO";
                case "power.output": return "POTENCIA DE GENERACIÓN";
                case "power.fuel.use": return "CONSUMO DE GENERADORES";
                case "log.risk": return "RIESGO EN RUTA";
                case "log.speed": return "VELOCIDAD DE CONVOY";
                case "log.payload": return "CARGA ÚTIL";
                case "log.fuel.use": return "CONSUMO DE FLOTA";
                case "log.air.fuel.use": return "CONSUMO AÉREO";
                case "fleet.wear": return "DESGASTE DE FLOTA";
                case "combat.threat": return "PRESIÓN ENEMIGA";
                case "combat.damage": return "EFICACIA DE FUEGO";
                case "combat.ammo.use": return "CONSUMO DE MUNICIÓN";
                case "combat.fort.repair": return "REPARACIÓN DE FORTIFICACIÓN";
                case "personnel.morale": return "MORAL";
                case "personnel.recovery": return "RECUPERACIÓN DE BAJAS";
                case "eco.salvage.yield": return "RENDIMIENTO DE SALVAMENTO";
                case "research.speed": return "VELOCIDAD DE ESTUDIO";
                default: return stat.ToUpperInvariant();
            }
        }

        public static string Describe(StatModifier m)
        {
            string name = NameOf(m.Stat);
            switch (m.Kind)
            {
                case ModifierKind.Add:
                    return name + " " + (m.Value >= 0 ? "+" : string.Empty) + m.Value.ToString("0.##", CultureInfo.InvariantCulture);
                case ModifierKind.Percent:
                    return name + " " + (m.Value >= 0 ? "+" : string.Empty) + (m.Value * 100).ToString("0.#", CultureInfo.InvariantCulture) + "%";
                default:
                    return name + " X" + m.Value.ToString("0.###", CultureInfo.InvariantCulture);
            }
        }

        /// <summary>Nombre legible de un contador de campaña.</summary>
        public static string CounterName(string key)
        {
            switch (key)
            {
                case "cal.days": return "JORNADAS CERRADAS";
                case "cal.nights": return "NOCHES RESISTIDAS";
                case "prog.upgrades.bought": return "OBRAS COMPLETADAS";
                case "prog.unlocks": return "AUTORIZACIONES CONCEDIDAS";
                case "prod.boxes": return "CAJAS CERRADAS";
                case "prod.rounds": return "CARTUCHOS FABRICADOS";
                case "prod.cycles.manual": return "CICLOS MANUALES";
                default: return key.ToUpperInvariant();
            }
        }

        /// <summary>
        /// Condición de autorización en lenguaje de mando ("CHATARRA RECIBIDA: 150 KG"),
        /// resolviendo nombres con el catálogo. Sin catálogo recurre a la descripción técnica.
        /// </summary>
        public static string DescribeCondition(Condition condition, ItemCatalog items, System.Func<string, string> nameOf = null)
        {
            string n = condition.AtLeast.ToString("0.##", CultureInfo.InvariantCulture);
            ItemId item;
            switch (condition.Kind)
            {
                case ConditionKind.Amount:
                    if (items != null && items.TryGet(condition.Key, out item))
                    {
                        ItemDefinition def = items[item];
                        return def.Name + " EN BASE: " + n + " " + def.Unit.ToUpperInvariant();
                    }

                    break;
                case ConditionKind.Received:
                    if (items != null && items.TryGet(condition.Key, out item))
                    {
                        ItemDefinition def = items[item];
                        return def.Name + " INGRESADO: " + n + " " + def.Unit.ToUpperInvariant();
                    }

                    break;
                case ConditionKind.Counter:
                    return CounterName(condition.Key) + ": " + n;
                case ConditionKind.Day:
                    return "CAMPAÑA EN D+" + n;
                case ConditionKind.UpgradeLevel:
                    return (nameOf != null ? nameOf(condition.Key) : condition.Key.ToUpperInvariant()) + " NIVEL " + n;
                case ConditionKind.Unlock:
                    return "AUTORIZACIÓN PREVIA: " + (nameOf != null ? nameOf(condition.Key) : condition.Key.ToUpperInvariant());
            }

            return condition.Describe().ToUpperInvariant();
        }
    }
}
