using System;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Text;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;
using Retaguardia.Industry.Lines;

namespace Retaguardia.Industry.Diagnostics
{
    /// <summary>
    /// Textos del diagnóstico (0.0.24), compartidos por los partes de radio y la presentación.
    /// Asignan memoria: la presentación solo los compone cuando cambia el análisis.
    /// </summary>
    public static class DiagnosisText
    {
        /// <summary>"LATÓN", "HUECO PARA 9MM", "ENERGÍA", "REPUESTOS".</summary>
        public static string Resource(LineBrake brake, ItemId item, ItemCatalog catalog)
        {
            string name = item.IsValid && catalog != null && item.Index < catalog.Count ? catalog[item].Name : null;
            switch (brake)
            {
                case LineBrake.Material:
                case LineBrake.Parts:
                    return name ?? "MATERIAL SIN IDENTIFICAR";
                case LineBrake.Storage:
                    return "HUECO PARA " + (name ?? "LA SALIDA");
                case LineBrake.Target:
                    return "TOPE CUBIERTO";
                case LineBrake.Power:
                    return "ENERGÍA";
                case LineBrake.Repair:
                    return "AVERÍAS";
                case LineBrake.Maintenance:
                    return "MANTENIMIENTO";
                case LineBrake.Wear:
                    return "DESGASTE";
                case LineBrake.Heat:
                    return "CALENTAMIENTO DE HORNOS";
                case LineBrake.Retool:
                    return "CAMBIOS DE UTILLAJE";
                case LineBrake.Refit:
                    return "REFORMAS DE PLANTA";
                case LineBrake.Safety:
                    return "INVESTIGACIÓN DE ACCIDENTES";
                case LineBrake.Off:
                    return "PARADA POR ORDEN";
                case LineBrake.Locked:
                    return "AUTORIZACIÓN DE UTILLAJE";
                default:
                    return "NINGUNO";
            }
        }

        public static string Resource(ResourceBrake resource, ItemCatalog catalog) => Resource(resource.Brake, resource.Item, catalog);

        /// <summary>Recurso de una identidad de <see cref="ResourceBrake.Key"/>.</summary>
        public static string ResourceOfKey(int key, ItemCatalog catalog)
        {
            if (key < 0) return string.Empty;
            return Resource((LineBrake)(key / 4096), new ItemId(key % 4096 - 1), catalog);
        }

        /// <summary>Freno dominante: "FALTA LATÓN", "SIN HUECO PARA 9MM", "SIN ENERGÍA", "SIN FRENO".</summary>
        public static string Brake(LineDiagnosis d, ItemCatalog catalog)
        {
            string item = d.BrakeItem.IsValid && catalog != null ? catalog[d.BrakeItem].Name : null;
            switch (d.Brake)
            {
                case LineBrake.None:
                    return "SIN FRENO";
                case LineBrake.Material:
                    return "FALTA " + (item ?? "MATERIAL");
                case LineBrake.Storage:
                    return "SIN HUECO PARA " + (item ?? "LA SALIDA");
                case LineBrake.Target:
                    return "TOPE CUBIERTO" + (item != null ? " DE " + item : string.Empty);
                case LineBrake.Power:
                    return "SIN ENERGÍA";
                case LineBrake.Parts:
                    return "AVERIADA SIN REPUESTOS";
                case LineBrake.Repair:
                    return "EN REPARACIÓN";
                case LineBrake.Maintenance:
                    return "EN MANTENIMIENTO";
                case LineBrake.Wear:
                    return "DESGASTE: CADENCIA REDUCIDA";
                case LineBrake.Heat:
                    return "HORNOS POR DEBAJO DE RÉGIMEN";
                case LineBrake.Retool:
                    return "CAMBIO DE UTILLAJE";
                case LineBrake.Refit:
                    return "REFORMA DE PLANTA";
                case LineBrake.Safety:
                    return "INVESTIGACIÓN DE ACCIDENTE";
                case LineBrake.Off:
                    return "PARADA POR ORDEN";
                case LineBrake.Locked:
                    return "UTILLAJE SIN AUTORIZACIÓN";
                default:
                    return string.Empty;
            }
        }

        /// <summary>"FALTA LATÓN 31%" o "SIN FRENO · A PLENA CARGA".</summary>
        public static string BrakeWithShare(LineDiagnosis d, ItemCatalog catalog)
        {
            if (d.Brake == LineBrake.None) return d.Minutes > 0 ? "SIN FRENO · A PLENA CARGA" : "SIN DATOS";
            return Brake(d, catalog) + " " + Percent(d.BrakeShare);
        }

        /// <summary>Causa raíz: "FUN-1 A PLENA CARGA: NO CUBRE LATÓN (FALTAN 120/H)".</summary>
        public static string Root(LineDiagnosis d, ItemCatalog catalog)
        {
            string item = d.RootItem.IsValid && catalog != null ? catalog[d.RootItem].Name : "MATERIAL";
            string who = d.RootLine != null ? d.RootLine.Callsign : string.Empty;
            switch (d.Root)
            {
                case RootCause.None:
                    return d.Constraint
                        ? "CUELLO DE BOTELLA DE " + Count(d.Constrains, "LÍNEA", "LÍNEAS") + ": TRABAJA A PLENA CARGA Y NO DA ABASTO"
                        : d.Brake == LineBrake.None ? "LÍNEA A PLENA CARGA" : "SIN CAUSA RAÍZ IDENTIFICADA";
                case RootCause.Capacity:
                    return who + " A PLENA CARGA: " + (d.RootOutlet ? "NO ABSORBE " : "NO CUBRE ") + item
                        + (d.RootGap > 1e-9 ? " (" + (d.RootOutlet ? "SOBRAN " : "FALTAN ") + Rate(d.RootGap) + ")" : string.Empty);
                case RootCause.NoProducer:
                    return "NINGUNA LÍNEA FABRICA " + item + (d.RootGap > 1e-9 ? " (FALTAN " + Rate(d.RootGap) + ")" : string.Empty);
                case RootCause.ManualOnly:
                    return item + " SOLO SE FABRICA EN PUESTOS MANUALES";
                case RootCause.External:
                    return item + " NO SE FABRICA EN BASE CENTRAL: DEPENDE DE ENTREGAS";
                case RootCause.Power:
                    return who + " SIN ENERGÍA: " + LineOperations.CutText(d.RootCut);
                case RootCause.Storage:
                    switch (d.RootRoom)
                    {
                        case RoomLimit.StockLimit:
                            return "LÍMITE DE EXISTENCIAS DE " + item + " ALCANZADO";
                        case RoomLimit.Facility:
                            return (d.RootPlace ?? "DEPÓSITO") + " AL " + Percent(d.RootFill) + " (TOPE DE PRIORIDAD " + d.RootPriority.ToLabel() + "): SIN ESPACIO PARA " + item;
                        default:
                            return "DEPÓSITO LLENO DE " + item + " SIN CONSUMO QUE LO ABSORBA";
                    }

                case RootCause.Maintenance:
                    switch (d.RootBrake)
                    {
                        case LineBrake.Repair:
                            return who + " EN REPARACIÓN";
                        case LineBrake.Maintenance:
                            return who + " EN MANTENIMIENTO PREVENTIVO";
                        case LineBrake.Parts:
                            return who + " AVERIADA SIN REPUESTOS";
                        default:
                            return who + " CON DESGASTE ALTO: CADENCIA REDUCIDA";
                    }

                case RootCause.Order:
                    return who + " PARADA POR ORDEN DEL MANDO";
                case RootCause.Target:
                    return d.RootLine != null && ReferenceEquals(d.RootLine, d.Line)
                        ? "DEMANDA CUBIERTA: TOPE DE " + item + " ALCANZADO"
                        : who + " RETENIDA POR SU TOPE DE " + item;
                case RootCause.Authorization:
                    return who + ": UTILLAJE PENDIENTE DE AUTORIZACIÓN";
                case RootCause.Transient:
                    return who + ": " + Transient(d.RootBrake);
                default:
                    return string.Empty;
            }
        }

        /// <summary>Recomendación: "AMPLIAR FUN-1 EN 2 MÁQUINAS".</summary>
        public static string Remedy(LineDiagnosis d, ItemCatalog catalog)
        {
            string who = d.RemedyLine != null ? d.RemedyLine.Callsign : string.Empty;
            switch (d.Remedy)
            {
                case RemedyKind.Expand:
                    return "AMPLIAR " + who + " EN " + Count((int)d.RemedyAmount, "MÁQUINA", "MÁQUINAS");
                case RemedyKind.Build:
                    return "CONSTRUIR " + (d.RemedyType != null ? d.RemedyType.Name : "LÍNEA") + (d.RemedyRecipe != null ? " CON UTILLAJE " + d.RemedyRecipe.Name : string.Empty);
                case RemedyKind.Retool:
                    return "MONTAR " + (d.RemedyRecipe != null ? d.RemedyRecipe.Name : "OTRO UTILLAJE") + " EN " + who;
                case RemedyKind.Start:
                    return "PONER EN MARCHA " + who;
                case RemedyKind.RaiseTarget:
                    return "ELEVAR EL TOPE DE " + who + " A " + LineOperations.FormatAmount(d.RemedyAmount);
                case RemedyKind.Maintain:
                    return "MANTENIMIENTO PREVENTIVO DE " + who;
                case RemedyKind.Priority:
                    return "PRIORIDAD ELÉCTRICA ALTA PARA " + who;
                case RemedyKind.Generation:
                    return d.RootCut == PowerCut.Rationed ? "REPONER GASÓLEO Y LEVANTAR EL RACIONAMIENTO"
                        : d.RootCut == PowerCut.NoCapacity ? "AMPLIAR GENERACIÓN O REPOSTAR LOS GRUPOS"
                        : "AMPLIAR GENERACIÓN O REDUCIR CARGA";
                case RemedyKind.Storage:
                    string item = d.RootItem.IsValid && catalog != null ? catalog[d.RootItem].Name : "LA SALIDA";
                    switch (d.RootRoom)
                    {
                        case RoomLimit.StockLimit:
                            return "ELEVAR O RETIRAR EL LÍMITE DE EXISTENCIAS DE " + item;
                        case RoomLimit.Facility:
                            return "DESPEJAR O AMPLIAR " + (d.RootPlace ?? "EL DEPÓSITO");
                        default:
                            return "DAR SALIDA A " + item + ", AMPLIAR SU DEPÓSITO O FIJAR TOPE";
                    }
                case RemedyKind.Wait:
                    return "SIN ORDEN NECESARIA: SITUACIÓN TRANSITORIA";
                case RemedyKind.Generator:
                    return d.RemedyGenerator != null ? "CONSTRUIR " + d.RemedyGenerator.Name : "CONSTRUIR GRUPO ELECTRÓGENO";
                case RemedyKind.StorageWork:
                    return d.RemedyUpgrade != null
                        ? "OBRA DE ALMACÉN: " + d.RemedyUpgrade.Name + " (NIVEL " + (int)d.RemedyAmount + ")" + (d.RemedyItem.IsValid && catalog != null ? " PARA QUE QUEPA LA OBRA DE " + catalog[d.RemedyItem].Name : string.Empty)
                        : "OBRA DE ALMACÉN";
                case RemedyKind.FillPriority:
                    return "PRIORIDAD DE LLENADO ALTA PARA " + (d.RootItem.IsValid && catalog != null ? catalog[d.RootItem].Name : "LA SALIDA") + " EN " + (d.RootPlace ?? "SU DEPÓSITO");
                default:
                    switch (d.Root)
                    {
                        case RootCause.Capacity:
                            return d.RemedyItem.IsValid && catalog != null
                                ? "AMPLIAR EL DEPÓSITO DE " + catalog[d.RemedyItem].Name + ": LA OBRA NO CABE EN ALMACÉN"
                                : "SIN AMPLIACIÓN POSIBLE: REFORMAR LA PLANTA";
                        case RootCause.External:
                            return "SIN ORDEN DISPONIBLE: ASEGURAR LAS ENTREGAS";
                        case RootCause.ManualOnly:
                            return "SIN LÍNEA PARA AUTOMATIZARLO: REFORZAR PUESTOS MANUALES";
                        case RootCause.NoProducer:
                            return "SIN EMPLAZAMIENTO NI LÍNEA LIBRE PARA FABRICARLO";
                        case RootCause.Target:
                            return "SIN ORDEN NECESARIA";
                        default:
                            return "SIN ORDEN DISPONIBLE";
                    }
            }
        }

        /// <summary>"PRN-1, PRN-2, EMP-1 +2": líneas cuyo freno dominante es el recurso.</summary>
        public static string LinesOf(DiagnosticsState state, ResourceBrake resource, int max)
        {
            var sb = new StringBuilder();
            int shown = 0, rest = 0;
            for (int i = 0; i < state.Lines.Count; i++)
            {
                LineDiagnosis d = state.Lines[i];
                if (!Matches(d, resource)) continue;
                if (shown < max)
                {
                    if (shown > 0) sb.Append(", ");
                    sb.Append(d.Line.Callsign);
                    shown++;
                }
                else
                {
                    rest++;
                }
            }

            if (rest > 0) sb.Append(" +").Append(rest.ToString(CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        /// <summary>La línea pertenece al recurso por su freno dominante.</summary>
        public static bool Matches(LineDiagnosis d, ResourceBrake resource)
        {
            if (ResourceBrake.IsBenign(d.Brake)) return false;
            LineBrake group = ResourceBrake.GroupOf(d.Brake);
            if (group != resource.Brake) return false;
            return group != LineBrake.Material && group != LineBrake.Storage || d.BrakeItem.Index == resource.Item.Index;
        }

        /// <summary>Parte de radio de un cuello de botella.</summary>
        public static string Alert(DiagnosticsState state, ResourceBrake resource, ItemCatalog catalog)
        {
            LineDiagnosis worst = resource.Worst;
            return "CUELLO DE BOTELLA: " + Resource(resource, catalog) + " FRENA " + Count(resource.Lines, "LÍNEA", "LÍNEAS")
                + " (" + LinesOf(state, resource, 4) + "): " + Amount(resource.Lost) + " LÍNEAS EQUIVALENTES PERDIDAS EN LA ÚLTIMA HORA. CAUSA RAÍZ: "
                + Root(worst, catalog) + ". RECOMENDACIÓN: " + Remedy(worst, catalog);
        }

        public static string Percent(double fraction) => NumberFormatter.FormatPercent(Math.Max(0, Math.Min(1, fraction)));

        // ------------------------------------------------------------------ compuestos (0.0.95)
        // Los mismos textos que sus funciones de cadena, compuestos en el compositor de la presentación: lo que cambia con
        // cada porcentaje se escribe sin crear cadenas y el panel solo crea la del texto que dice otra cosa.

        /// <summary>El mismo texto que <see cref="Percent"/>.</summary>
        public static TextComposer AddPercent(TextComposer into, double fraction) => NumberFormatter.AddPercent(into, Math.Max(0, Math.Min(1, fraction)));

        /// <summary>El mismo texto que <see cref="Count"/>.</summary>
        public static TextComposer AddCount(TextComposer into, int n, string one, string many) => into.Add(n).Add(' ').Add(n == 1 ? one : many);

        /// <summary>El mismo texto que <see cref="Resource(LineBrake, ItemId, ItemCatalog)"/>.</summary>
        public static TextComposer AddResource(TextComposer into, LineBrake brake, ItemId item, ItemCatalog catalog)
        {
            if (brake != LineBrake.Storage) return into.Add(Resource(brake, item, catalog)); // Un nombre o un literal: no crea cadenas.
            string name = item.IsValid && catalog != null && item.Index < catalog.Count ? catalog[item].Name : null;
            return into.Add("HUECO PARA ").Add(name ?? "LA SALIDA");
        }

        /// <summary>El mismo texto que <see cref="ResourceOfKey"/>.</summary>
        public static TextComposer AddResourceOfKey(TextComposer into, int key, ItemCatalog catalog)
        {
            if (key < 0) return into;
            return AddResource(into, (LineBrake)(key / 4096), new ItemId(key % 4096 - 1), catalog);
        }

        /// <summary>El mismo texto que <see cref="Rate"/>.</summary>
        public static TextComposer AddRate(TextComposer into, double perHour) => NumberFormatter.AddFormat(into, perHour).Add("/H");

        /// <summary>El mismo texto que <see cref="Amount"/>.</summary>
        public static TextComposer AddAmount(TextComposer into, double value) => into.Add(value, "0.0");

        /// <summary>El mismo texto que <see cref="LinesOf"/>.</summary>
        public static TextComposer AddLinesOf(TextComposer into, DiagnosticsState state, ResourceBrake resource, int max)
        {
            int shown = 0, rest = 0;
            for (int i = 0; i < state.Lines.Count; i++)
            {
                LineDiagnosis d = state.Lines[i];
                if (!Matches(d, resource)) continue;
                if (shown < max)
                {
                    if (shown > 0) into.Add(", ");
                    into.Add(d.Line.Callsign);
                    shown++;
                }
                else
                {
                    rest++;
                }
            }

            return rest > 0 ? into.Add(" +").Add(rest) : into;
        }

        /// <summary>El mismo texto que <see cref="Brake"/>.</summary>
        public static TextComposer AddBrake(TextComposer into, LineDiagnosis d, ItemCatalog catalog)
        {
            string item = d.BrakeItem.IsValid && catalog != null ? catalog[d.BrakeItem].Name : null;
            switch (d.Brake)
            {
                case LineBrake.Material:
                    return into.Add("FALTA ").Add(item ?? "MATERIAL");
                case LineBrake.Storage:
                    return into.Add("SIN HUECO PARA ").Add(item ?? "LA SALIDA");
                case LineBrake.Target:
                    into.Add("TOPE CUBIERTO");
                    return item != null ? into.Add(" DE ").Add(item) : into;
                default:
                    return into.Add(Brake(d, catalog)); // Los demás frenos son literales.
            }
        }

        /// <summary>El mismo texto que <see cref="BrakeWithShare"/>.</summary>
        public static TextComposer AddBrakeWithShare(TextComposer into, LineDiagnosis d, ItemCatalog catalog)
        {
            if (d.Brake == LineBrake.None) return into.Add(d.Minutes > 0 ? "SIN FRENO · A PLENA CARGA" : "SIN DATOS");
            return AddPercent(AddBrake(into, d, catalog).Add(' '), d.BrakeShare);
        }

        /// <summary>El mismo texto que <see cref="Root"/> (0.0.95).</summary>
        public static TextComposer AddRoot(TextComposer into, LineDiagnosis d, ItemCatalog catalog)
        {
            string item = d.RootItem.IsValid && catalog != null ? catalog[d.RootItem].Name : "MATERIAL";
            string who = d.RootLine != null ? d.RootLine.Callsign : string.Empty;
            switch (d.Root)
            {
                case RootCause.None:
                    if (!d.Constraint) return into.Add(d.Brake == LineBrake.None ? "LÍNEA A PLENA CARGA" : "SIN CAUSA RAÍZ IDENTIFICADA");
                    return AddCount(into.Add("CUELLO DE BOTELLA DE "), d.Constrains, "LÍNEA", "LÍNEAS").Add(": TRABAJA A PLENA CARGA Y NO DA ABASTO");
                case RootCause.Capacity:
                    into.Add(who).Add(" A PLENA CARGA: ").Add(d.RootOutlet ? "NO ABSORBE " : "NO CUBRE ").Add(item);
                    return d.RootGap > 1e-9 ? AddRate(into.Add(" (").Add(d.RootOutlet ? "SOBRAN " : "FALTAN "), d.RootGap).Add(')') : into;
                case RootCause.NoProducer:
                    into.Add("NINGUNA LÍNEA FABRICA ").Add(item);
                    return d.RootGap > 1e-9 ? AddRate(into.Add(" (FALTAN "), d.RootGap).Add(')') : into;
                case RootCause.ManualOnly:
                    return into.Add(item).Add(" SOLO SE FABRICA EN PUESTOS MANUALES");
                case RootCause.External:
                    return into.Add(item).Add(" NO SE FABRICA EN BASE CENTRAL: DEPENDE DE ENTREGAS");
                case RootCause.Power:
                    return into.Add(who).Add(" SIN ENERGÍA: ").Add(LineOperations.CutText(d.RootCut));
                case RootCause.Storage:
                    switch (d.RootRoom)
                    {
                        case RoomLimit.StockLimit:
                            return into.Add("LÍMITE DE EXISTENCIAS DE ").Add(item).Add(" ALCANZADO");
                        case RoomLimit.Facility:
                            AddPercent(into.Add(d.RootPlace ?? "DEPÓSITO").Add(" AL "), d.RootFill);
                            return into.Add(" (TOPE DE PRIORIDAD ").Add(d.RootPriority.ToLabel()).Add("): SIN ESPACIO PARA ").Add(item);
                        default:
                            return into.Add("DEPÓSITO LLENO DE ").Add(item).Add(" SIN CONSUMO QUE LO ABSORBA");
                    }

                case RootCause.Maintenance:
                    into.Add(who);
                    switch (d.RootBrake)
                    {
                        case LineBrake.Repair:
                            return into.Add(" EN REPARACIÓN");
                        case LineBrake.Maintenance:
                            return into.Add(" EN MANTENIMIENTO PREVENTIVO");
                        case LineBrake.Parts:
                            return into.Add(" AVERIADA SIN REPUESTOS");
                        default:
                            return into.Add(" CON DESGASTE ALTO: CADENCIA REDUCIDA");
                    }

                case RootCause.Order:
                    return into.Add(who).Add(" PARADA POR ORDEN DEL MANDO");
                case RootCause.Target:
                    return d.RootLine != null && ReferenceEquals(d.RootLine, d.Line)
                        ? into.Add("DEMANDA CUBIERTA: TOPE DE ").Add(item).Add(" ALCANZADO")
                        : into.Add(who).Add(" RETENIDA POR SU TOPE DE ").Add(item);
                case RootCause.Authorization:
                    return into.Add(who).Add(": UTILLAJE PENDIENTE DE AUTORIZACIÓN");
                case RootCause.Transient:
                    return into.Add(who).Add(": ").Add(Transient(d.RootBrake));
                default:
                    return into;
            }
        }

        /// <summary>El mismo texto que <see cref="Remedy"/> (0.0.95).</summary>
        public static TextComposer AddRemedy(TextComposer into, LineDiagnosis d, ItemCatalog catalog)
        {
            string who = d.RemedyLine != null ? d.RemedyLine.Callsign : string.Empty;
            switch (d.Remedy)
            {
                case RemedyKind.Expand:
                    return AddCount(into.Add("AMPLIAR ").Add(who).Add(" EN "), (int)d.RemedyAmount, "MÁQUINA", "MÁQUINAS");
                case RemedyKind.Build:
                    into.Add("CONSTRUIR ").Add(d.RemedyType != null ? d.RemedyType.Name : "LÍNEA");
                    return d.RemedyRecipe != null ? into.Add(" CON UTILLAJE ").Add(d.RemedyRecipe.Name) : into;
                case RemedyKind.Retool:
                    return into.Add("MONTAR ").Add(d.RemedyRecipe != null ? d.RemedyRecipe.Name : "OTRO UTILLAJE").Add(" EN ").Add(who);
                case RemedyKind.Start:
                    return into.Add("PONER EN MARCHA ").Add(who);
                case RemedyKind.RaiseTarget:
                    return LineOperations.AddFormatAmount(into.Add("ELEVAR EL TOPE DE ").Add(who).Add(" A "), d.RemedyAmount);
                case RemedyKind.Maintain:
                    return into.Add("MANTENIMIENTO PREVENTIVO DE ").Add(who);
                case RemedyKind.Priority:
                    return into.Add("PRIORIDAD ELÉCTRICA ALTA PARA ").Add(who);
                case RemedyKind.Storage:
                    string item = d.RootItem.IsValid && catalog != null ? catalog[d.RootItem].Name : "LA SALIDA";
                    switch (d.RootRoom)
                    {
                        case RoomLimit.StockLimit:
                            return into.Add("ELEVAR O RETIRAR EL LÍMITE DE EXISTENCIAS DE ").Add(item);
                        case RoomLimit.Facility:
                            return into.Add("DESPEJAR O AMPLIAR ").Add(d.RootPlace ?? "EL DEPÓSITO");
                        default:
                            return into.Add("DAR SALIDA A ").Add(item).Add(", AMPLIAR SU DEPÓSITO O FIJAR TOPE");
                    }
                case RemedyKind.Generator:
                    return d.RemedyGenerator != null ? into.Add("CONSTRUIR ").Add(d.RemedyGenerator.Name) : into.Add("CONSTRUIR GRUPO ELECTRÓGENO");
                case RemedyKind.StorageWork:
                    if (d.RemedyUpgrade == null) return into.Add("OBRA DE ALMACÉN");
                    into.Add("OBRA DE ALMACÉN: ").Add(d.RemedyUpgrade.Name).Add(" (NIVEL ").Add((int)d.RemedyAmount).Add(')');
                    return d.RemedyItem.IsValid && catalog != null ? into.Add(" PARA QUE QUEPA LA OBRA DE ").Add(catalog[d.RemedyItem].Name) : into;
                case RemedyKind.FillPriority:
                    return into.Add("PRIORIDAD DE LLENADO ALTA PARA ").Add(d.RootItem.IsValid && catalog != null ? catalog[d.RootItem].Name : "LA SALIDA")
                        .Add(" EN ").Add(d.RootPlace ?? "SU DEPÓSITO");
                case RemedyKind.Generation:
                case RemedyKind.Wait:
                    return into.Add(Remedy(d, catalog)); // Literales: no crean cadenas.
                default:
                    if (d.Root == RootCause.Capacity && d.RemedyItem.IsValid && catalog != null)
                    {
                        return into.Add("AMPLIAR EL DEPÓSITO DE ").Add(catalog[d.RemedyItem].Name).Add(": LA OBRA NO CABE EN ALMACÉN");
                    }

                    return into.Add(Remedy(d, catalog)); // Los demás, literales.
            }
        }

        /// <summary>"120/H".</summary>
        public static string Rate(double perHour) => NumberFormatter.Format(perHour) + "/H";

        /// <summary>"1.4".</summary>
        public static string Amount(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);

        public static string Count(int n, string one, string many) => n.ToString(CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many);

        private static string Transient(LineBrake brake)
        {
            switch (brake)
            {
                case LineBrake.Heat:
                    return "HORNOS EN CALENTAMIENTO";
                case LineBrake.Retool:
                    return "CAMBIO DE UTILLAJE EN CURSO";
                case LineBrake.Refit:
                    return "REFORMA DE PLANTA EN CURSO";
                default:
                    return "INVESTIGACIÓN DE ACCIDENTE EN CURSO";
            }
        }
    }
}
