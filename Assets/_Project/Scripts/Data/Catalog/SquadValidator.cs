using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Validación de squads.json y de la guarnición inicial de perimeter.json (0.0.42): plantilla
    /// de 1 a 16 hombres con un jefe como mucho; los equipos de arma con un tirador y un cargador, y
    /// las escuadras de fusileros sin ellos; calibre acorde con la clase de escuadra; fuego indirecto
    /// solo en los morteros; material y horas de formación; autorizaciones conocidas. Cada sector
    /// empieza con alguna escuadra de tiro directo, sin pasar de sus plazas, y las escuadras de tiro
    /// directo guarnecen un acceso del propio sector y las de fuego indirecto ninguno.
    /// </summary>
    internal static class SquadValidator
    {
        public static void Validate(CatalogReader r, List<UnlockDefinition> unlocks, List<SquadDefinition> squads, List<PerimeterDefinition> perimeters)
        {
            var unlockIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (UnlockDefinition u in unlocks) unlockIds.Add(u.Id);
            foreach (SquadDefinition s in squads)
            {
                string where = "squads.json [" + s.Id + "]: ";
                if (s.Men < 1 || s.Men > 16) r.Error(where + "la plantilla debe tener de 1 a 16 hombres.");
                if (s.CountOf(CrewRole.Leader) > 1) r.Error(where + "una escuadra tiene un jefe como mucho.");
                int gunners = s.CountOf(CrewRole.Gunner);
                int loaders = s.CountOf(CrewRole.Loader);
                if (s.WeaponTeam && (gunners != 1 || loaders != 1)) r.Error(where + "un equipo de arma exige un tirador y un cargador.");
                if (!s.WeaponTeam && (gunners > 0 || loaders > 0)) r.Error(where + "una escuadra de fusileros no lleva tirador ni cargador de arma.");
                if (s.Indirect != (s.Kind == SquadKind.Mortar)) r.Error(where + "solo los morteros hacen fuego indirecto.");
                if (s.Caliber != null && s.Caliber.WeaponClass != ClassOf(s.Kind))
                    r.Error(where + "el calibre " + s.Caliber.Id + " no corresponde a una escuadra de clase " + s.Kind + ".");
                if (s.FormCost.Count == 0) r.Error(where + "formar una escuadra exige material.");
                if (s.AmmoLoad < s.Burst) r.Error(where + "la dotación a mano no alcanza para una ráfaga.");
                if (s.Sidearm != null && s.Caliber != null && s.Sidearm.Id == s.Caliber.Id) r.Error(where + "el arma personal no puede ser del calibre del arma principal.");
                if (s.Sidearm != null && s.SideLoad < s.SideBurst) r.Error(where + "la dotación del arma personal no alcanza para una ráfaga.");
                if (s.Sidearm == null && s.DryFire > 0) r.Error(where + "sin arma personal, una escuadra sin munición no conserva fuego.");
                if (s.HeavyOnly && s.Kind != SquadKind.AntiTank) r.Error(where + "solo el equipo contracarro reserva el fuego para masas y acorazados.");
                if (s.Unlock.Length > 0 && !unlockIds.Contains(s.Unlock)) r.Error(where + "autorización desconocida '" + s.Unlock + "'.");
            }

            foreach (PerimeterDefinition p in perimeters)
            {
                string where = "perimeter.json [" + p.Id + "]: ";
                if (p.Garrison.Count > p.GarrisonSlots) r.Error(where + "la guarnición inicial (" + p.Garrison.Count + ") supera las plazas del sector (" + p.GarrisonSlots + ").");
                bool direct = false;
                foreach (GarrisonPostDefinition g in p.Garrison)
                {
                    if (g.Squad.Indirect && g.Approach != null) r.Error(where + "una escuadra de fuego indirecto no guarnece un acceso.");
                    if (!g.Squad.Indirect && g.Approach == null) r.Error(where + "una escuadra de tiro directo guarnece un acceso.");
                    direct |= !g.Squad.Indirect;
                }

                if (!direct) r.Error(where + "el sector debe empezar con alguna escuadra de tiro directo.");
            }
        }

        public static WeaponClass ClassOf(SquadKind kind)
        {
            switch (kind)
            {
                case SquadKind.MachineGun: return WeaponClass.MachineGun;
                case SquadKind.HeavyMachineGun: return WeaponClass.HeavyMachineGun;
                case SquadKind.AntiTank: return WeaponClass.AntiTank;
                case SquadKind.Mortar: return WeaponClass.Mortar;
                default: return WeaponClass.Rifle;
            }
        }
    }
}
