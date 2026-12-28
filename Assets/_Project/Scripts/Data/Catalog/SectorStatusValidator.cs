using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Validación de integrity.json y sectorstatus.json (0.0.46): un factor de cada clase con pesos que
    /// suman 1; los cuatro estados una vez cada uno, con suelos decrecientes de verde a rojo (el rojo
    /// desde 0), márgenes de histéresis para volver al verde y al ámbar que no saltan un estado, recuperación del control que no crece al
    /// empeorar y pérdida por infiltración que no baja; el caído con repliegue, pérdida de control sin
    /// guarnición y presión sobre los vecinos.
    /// </summary>
    internal static class SectorStatusValidator
    {
        public static void Validate(CatalogReader r, List<IntegrityFactorDefinition> factors, List<SectorStatusDefinition> statuses)
        {
            var kinds = new HashSet<IntegrityFactor>();
            double total = 0;
            foreach (IntegrityFactorDefinition f in factors)
            {
                if (!kinds.Add(f.Factor)) r.Error("integrity.json [" + f.Id + "]: factor " + f.Factor + " repetido.");
                total += f.Weight;
            }

            foreach (IntegrityFactor kind in (IntegrityFactor[])Enum.GetValues(typeof(IntegrityFactor)))
            {
                if (!kinds.Contains(kind)) r.Error("integrity.json: falta el factor " + kind + ".");
            }

            if (factors.Count > 0 && Math.Abs(total - 1) > 1e-6) r.Error("integrity.json: los pesos de los factores suman " + total.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ", no 1.");

            var byKind = new SectorStatusDefinition[4];
            foreach (SectorStatusDefinition s in statuses)
            {
                int i = (int)s.Status;
                if (i < 0 || i >= byKind.Length) continue;
                if (byKind[i] != null) r.Error("sectorstatus.json [" + s.Id + "]: estado " + s.Status + " repetido.");
                byKind[i] = s;
            }

            for (int i = 0; i < byKind.Length; i++)
            {
                if (byKind[i] == null) r.Error("sectorstatus.json: falta el estado " + (SectorStatus)i + ".");
            }

            SectorStatusDefinition green = byKind[0], amber = byKind[1], red = byKind[2], fallen = byKind[3];
            if (green == null || amber == null || red == null || fallen == null) return;
            if (!(green.Floor > amber.Floor && amber.Floor > red.Floor)) r.Error("sectorstatus.json: los suelos del índice tienen que bajar de verde a ámbar y a rojo.");
            if (red.Floor > 1e-9) r.Error("sectorstatus.json [" + red.Id + "]: el rojo rige desde el índice 0.");
            if (green.Margin < 1e-9 || amber.Margin < 1e-9) r.Error("sectorstatus.json: el verde y el ámbar necesitan margen de histéresis para volver a ellos.");
            if (red.Margin > 1e-9) r.Error("sectorstatus.json [" + red.Id + "]: el rojo no lleva margen: no se vuelve a él por el índice.");
            if (amber.Floor + amber.Margin >= green.Floor) r.Error("sectorstatus.json [" + amber.Id + "]: el margen lleva la vuelta al ámbar por encima del suelo del verde.");
            if (green.Floor + green.Margin > 1) r.Error("sectorstatus.json [" + green.Id + "]: con el margen, la vuelta al verde exige un índice mayor que 1.");
            if (!(green.ControlPerHour >= amber.ControlPerHour && amber.ControlPerHour >= red.ControlPerHour)) r.Error("sectorstatus.json: la recuperación del control no puede crecer al empeorar el estado.");
            if (green.ControlPerHour <= 0) r.Error("sectorstatus.json [" + green.Id + "]: un sector en verde recupera el control del interior.");
            if (!(green.BreachLoss > 0 && green.BreachLoss <= amber.BreachLoss && amber.BreachLoss <= red.BreachLoss)) r.Error("sectorstatus.json: la pérdida por infiltración es positiva y no baja al empeorar el estado.");
            if (!(green.BreachCap > 0 && green.BreachCap <= amber.BreachCap && amber.BreachCap <= red.BreachCap && red.BreachCap < 100))
                r.Error("sectorstatus.json: el tope por infiltración es positivo, no baja al empeorar el estado y ninguna infiltración sola hace caer un sector con el control completo.");
            if (fallen.AbandonPerHour <= 0) r.Error("sectorstatus.json [" + fallen.Id + "]: un sector sin nadie en posición pierde el control (abandonPerHour).");
            if (fallen.Flank < 1) r.Error("sectorstatus.json [" + fallen.Id + "]: el flanco que da a un sector caído no puede recibir menos presión.");
            if (fallen.Precedence < 2) r.Error("sectorstatus.json [" + fallen.Id + "]: la caída de un sector se da con precedencia inmediata o flash.");
        }
    }
}
