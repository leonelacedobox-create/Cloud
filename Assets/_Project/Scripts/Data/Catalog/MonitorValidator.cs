using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Validación de threatbands.json (0.0.52): los cinco escalones de amenaza, uno por clase, el más bajo
    /// desde 0 contactos por hora y los de actividad ordinaria con umbrales que suben.
    /// </summary>
    internal static class MonitorValidator
    {
        public static void Validate(CatalogReader r, List<ThreatBandDefinition> bands)
        {
            if (bands.Count == 0) return;
            var byBand = new ThreatBandDefinition[5];
            foreach (ThreatBandDefinition b in bands)
            {
                int i = (int)b.Band;
                if (i < 0 || i >= byBand.Length) continue;
                if (byBand[i] != null) r.Error("threatbands.json [" + b.Id + "]: escalón repetido " + b.Band + ".");
                byBand[i] = b;
            }

            for (int i = 0; i < byBand.Length; i++)
            {
                if (byBand[i] == null)
                {
                    r.Error("threatbands.json: falta el escalón " + (ThreatBand)i + ".");
                    return;
                }
            }

            if (byBand[0].PerHour > 1e-9) r.Error("threatbands.json [" + byBand[0].Id + "]: el escalón más bajo rige desde 0 contactos por hora.");
            for (int i = 1; i < (int)ThreatBand.Horde; i++)
            {
                if (byBand[i].PerHour <= byBand[i - 1].PerHour)
                {
                    r.Error("threatbands.json [" + byBand[i].Id + "]: los contactos por hora tienen que quedar por encima de los de " + byBand[i - 1].Name + ".");
                }
            }
        }
    }
}
