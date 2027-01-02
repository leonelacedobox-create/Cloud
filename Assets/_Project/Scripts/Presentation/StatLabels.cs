using System;
using System.Globalization;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Text;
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
                case "storage.cap.fuel": return "CAPACIDAD DEL PARQUE DE COMBUSTIBLES";
                case "fleet.fuel": return "CONSUMO DE GASÓLEO DE LA FLOTA";
                case "manual.fuel.yield": return "RENDIMIENTO DEL TRASVASE DE COMBUSTIBLE";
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
                case "log.breakdown": return "AVERÍAS EN RUTA";
                case "log.escort.fire": return "POTENCIA DE FUEGO DE ESCOLTA";
                case "log.upkeep": return "CONSUMO DE LOS PUESTOS AVANZADOS";
                case "log.engineers": return "SECCIONES DE ZAPADORES";
                case "log.works.speed": return "RITMO DE OBRAS DE VÍAS";
                case "log.payload": return "CARGA ÚTIL";
                case "log.fuel.use": return "CONSUMO DE FLOTA";
                case "log.air.fuel.use": return "CONSUMO AÉREO";
                case "log.air.threat": return "FUEGO ANTIAÉREO";
                case "fleet.wear": return "DESGASTE DE FLOTA";
                case "fleet.capacity": return "PLAZAS DEL PARQUE MÓVIL";
                case "fleet.bays": return "NAVES DE PREPARACIÓN";
                case "fleet.pump": return "CAUDAL DEL SURTIDOR";
                case "fleet.repair.bays": return "FOSOS DE REPARACIÓN";
                case "fleet.repair.speed": return "RITMO DEL TALLER DEL PARQUE";
                case "combat.threat": return "PRESIÓN ENEMIGA";
                case "combat.damage": return "EFICACIA DE FUEGO";
                case "combat.ammo.use": return "CONSUMO DE MUNICIÓN";
                case "combat.fort.repair": return "REPARACIÓN DE FORTIFICACIÓN";
                case "combat.watch": return "VIGILANCIA DEL PERÍMETRO";
                case "combat.engineers": return "SECCIONES DE ZAPADORES POR SECTOR";
                case "personnel.morale": return "MORAL";
                case "personnel.recovery": return "RECUPERACIÓN DE BAJAS";
                case "personnel.replacements": return "REEMPLAZOS DIARIOS DEL ALTO MANDO";
                case "personnel.reserve": return "TOPE DE LA RESERVA DE REEMPLAZOS";
                case "personnel.training": return "EXPERIENCIA DE LOS REEMPLAZOS";
                case "personnel.ncos": return "CABOS EN CADA REMESA DE REEMPLAZOS";
                case "combat.warning": return "HORAS DE PREAVISO DE PICOS Y HORDAS";
                case "combat.casualties": return "BAJAS EN COMBATE";
                case "combat.lethality": return "MUERTOS EN COMBATE";
                case "eco.salvage.yield": return "RENDIMIENTO DE SALVAMENTO";
                case "research.speed": return "VELOCIDAD DE ESTUDIO";
                case "research.analysts": return "ANALISTAS DE LA SECCIÓN TÉCNICA";
                case "doctrine.speed": return "VELOCIDAD DE REDACCIÓN DE DOCTRINA";
                case "doctrine.officers": return "OFICIALES DE LA OFICINA DE DOCTRINA";
                case "prestige.valuation": return "VALORACIÓN DE LA CAMPAÑA";
                case "personnel.cadre.front": return "PLAZAS DEL CUADRO DE VETERANOS";
                case "personnel.cadre.rear": return "PLAZAS DE MAESTROS DE RETAGUARDIA";
                case "storage.cap.provisions": return "CAPACIDAD DE LA CÁMARA DE VÍVERES";
                case "personnel.rear.allotment": return "RACIONES DIARIAS SOBRE EL CUPO";
                case "personnel.morale.front": return "MORAL DEL FRENTE";
                case "personnel.morale.rear": return "MORAL DE RETAGUARDIA";
                case "command.orders.slots": return "PLAZAS DE ORDEN EJECUTIVA SIMULTÁNEA";
                case "command.orders.cooldown": return "ENFRIAMIENTO DE LAS ÓRDENES EJECUTIVAS";
                case "log.radio.operators": return "PUESTOS DE OPERADOR DE LA RED DE TRÁNSITO";
                case "log.radio.range": return "ALCANCE DE LA RED DE TRÁNSITO";
                case "log.radio.crews": return "EQUIPOS DE ENLACE DE LA RED DE TRÁNSITO";
                case "log.salvage.teams": return "CUADRILLAS DE SALVAMENTO";
                case "log.salvage.capacity": return "CAPACIDAD DE SALVAMENTO";
                case "log.salvage.eod": return "DETECCIÓN DE ARTEFACTOS EN SALVAMENTO";
                case "log.radio.warning": return "AVISOS DE EMBOSCADA DE LA RED DE TRÁNSITO";
                default:
                    if (stat.StartsWith("sector.upkeep.", System.StringComparison.Ordinal)) return "CONSUMO DEL PUESTO " + stat.Substring("sector.upkeep.".Length).ToUpperInvariant();
                    return LineStatName(stat) ?? stat.ToUpperInvariant();
            }
        }

        private static readonly string[] LineFamilies = { "press", "pack", "foundry", "refinery", "diesel", "workshop", "heavy", "explosives", "recycling" };

        private static readonly string[] LineFamilyNames = { "PRENSA", "EMPAQUETADO", "FUNDICIÓN", "REFINERÍA", "DIÉSEL", "TALLER", "CALIBRE PESADO", "EXPLOSIVOS", "RECICLAJE" };

        private static readonly string[] LineKinds = { "speed", "yield", "power", "wear", "machines", "reject", "risk" };

        private static readonly string[] LineKindNames =
        {
            "CADENCIA DE ", "RENDIMIENTO DE ", "CONSUMO ELÉCTRICO DE ", "DESGASTE DE ", "PLAZAS DE MÁQUINA DE ", "RECHAZO EN BANCO DE ", "RIESGO DE ACCIDENTE DE ",
        };

        /// <summary>Los nombres de cada estadística de línea, compuestos una vez (0.0.95).</summary>
        private static readonly string[] LineNames = BuildLineNames();

        private static string[] BuildLineNames()
        {
            var names = new string[LineFamilies.Length * LineKinds.Length];
            for (int f = 0; f < LineFamilies.Length; f++)
            {
                for (int k = 0; k < LineKinds.Length; k++) names[f * LineKinds.Length + k] = LineKindNames[k] + LineFamilyNames[f];
            }

            return names;
        }

        /// <summary>
        /// Estadísticas propias de un tipo de línea ("ind.press.speed" → "CADENCIA DE PRENSA");
        /// null si no lo es. Desde la 0.0.95 compara por tramos y da el nombre de la tabla, sin crear cadenas.
        /// </summary>
        private static string LineStatName(string stat)
        {
            if (!stat.StartsWith("ind.", System.StringComparison.Ordinal)) return null;
            int dot = stat.IndexOf('.', 4);
            if (dot < 0) return null;
            int family = IndexOf(LineFamilies, stat.AsSpan(4, dot - 4));
            if (family < 0) return null;
            int kind = IndexOf(LineKinds, stat.AsSpan(dot + 1));
            return kind < 0 ? null : LineNames[family * LineKinds.Length + kind];
        }

        private static int IndexOf(string[] names, ReadOnlySpan<char> part)
        {
            for (int i = 0; i < names.Length; i++)
            {
                if (part.SequenceEqual(names[i].AsSpan())) return i;
            }

            return -1;
        }

        /// <summary>
        /// Efecto en lenguaje de mando con el cambio neto: "CADENCIA DE PRENSA +15%",
        /// "CONSUMO ELÉCTRICO DE PRENSA −15%", "PLAZAS DE MÁQUINA DE PRENSA +2".
        /// </summary>
        public static string DescribeEffect(StatModifier m)
        {
            string name = NameOf(m.Stat);
            switch (m.Kind)
            {
                case ModifierKind.Add:
                    return name + " " + (m.Value >= 0 ? "+" : "−") + System.Math.Abs(m.Value).ToString("0.##", CultureInfo.InvariantCulture);
                case ModifierKind.Percent:
                    return name + " " + Signed(m.Value);
                default:
                    return name + " " + Signed(m.Value - 1);
            }
        }

        private static string Signed(double fraction)
        {
            return (fraction >= 0 ? "+" : "−") + (System.Math.Abs(fraction) * 100).ToString("0.#", CultureInfo.InvariantCulture) + " %";
        }

        /// <summary>El mismo texto que <see cref="DescribeEffect"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.95).</summary>
        public static TextComposer AddDescribeEffect(TextComposer into, StatModifier m)
        {
            into.Add(NameOf(m.Stat)).Add(' ');
            switch (m.Kind)
            {
                case ModifierKind.Add:
                    return into.Add(m.Value >= 0 ? "+" : "−").Add(System.Math.Abs(m.Value), "0.##");
                case ModifierKind.Percent:
                    return AddSigned(into, m.Value);
                default:
                    return AddSigned(into, m.Value - 1);
            }
        }

        private static TextComposer AddSigned(TextComposer into, double fraction) => into.Add(fraction >= 0 ? "+" : "−").Add(System.Math.Abs(fraction) * 100, "0.#").Add(" %");

        public static string Describe(StatModifier m)
        {
            string name = NameOf(m.Stat);
            switch (m.Kind)
            {
                case ModifierKind.Add:
                    return name + " " + (m.Value >= 0 ? "+" : string.Empty) + m.Value.ToString("0.##", CultureInfo.InvariantCulture);
                case ModifierKind.Percent:
                    return name + " " + (m.Value >= 0 ? "+" : string.Empty) + (m.Value * 100).ToString("0.#", CultureInfo.InvariantCulture) + " %";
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
