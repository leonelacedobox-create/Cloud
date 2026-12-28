using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Validación de firesupport.json (0.0.49): una misión por clase; el hostigamiento con cadencia y
    /// algún efecto sobre los contactos; la barrera y la protección final con salva y eficacia por
    /// granada; la protección final con desgaste evitado; piezas para la cobertura y reserva del plan
    /// automático por debajo de la dotación de una pieza.
    /// </summary>
    internal static class FireSupportValidator
    {
        /// <summary>Granadas que lleva a mano una pieza de 81 mm (squads.json); la reserva queda por debajo.</summary>
        public const int MaxReserve = 15;

        public static void Validate(CatalogReader r, List<FireMissionDefinition> missions)
        {
            if (missions.Count == 0) return;
            var byKind = new FireMissionDefinition[3];
            foreach (FireMissionDefinition m in missions)
            {
                string where = "firesupport.json [" + m.Id + "]: ";
                int i = (int)m.Kind;
                if (i >= 0 && i < byKind.Length)
                {
                    if (byKind[i] != null) r.Error(where + "misión repetida " + m.Kind + ".");
                    byKind[i] = m;
                }

                if (m.Tubes < 1) r.Error(where + "la cobertura necesita al menos una pieza.");
                if (m.Reserve > MaxReserve) r.Error(where + "la reserva del plan automático no puede pasar de la dotación de una pieza.");
                switch (m.Kind)
                {
                    case FireMissionKind.Harass:
                        if (m.Rate <= 1e-9) r.Error(where + "el hostigamiento necesita cadencia (granadas por pieza y hora).");
                        if (m.Suppression <= 1e-9 && m.Attrition <= 1e-9) r.Error(where + "el hostigamiento tiene que evitar contactos o batir grupos.");
                        if (m.Suppression >= 1 || m.Attrition >= 1) r.Error(where + "el hostigamiento no puede evitar todos los contactos ni batir grupos enteros.");
                        if (m.Minutes < 30) r.Error(where + "el hostigamiento dura al menos 30 minutos.");
                        break;
                    default:
                        if (m.Salvo < 1) r.Error(where + "la misión necesita salva (granadas por pieza y grupo).");
                        if (m.Kill <= 1e-9) r.Error(where + "la misión necesita eficacia por granada.");
                        if (m.Minutes < 30) r.Error(where + "la misión dura al menos 30 minutos.");
                        break;
                }

                if (m.Kind == FireMissionKind.FinalProtective && (m.WearCut <= 1e-9 || m.WearCut >= 1)) r.Error(where + "la protección final evita parte del desgaste, nunca todo.");
            }

            for (int i = 0; i < byKind.Length; i++)
            {
                if (byKind[i] == null) r.Error("firesupport.json: falta la misión " + (FireMissionKind)i + ".");
            }
        }
    }
}
