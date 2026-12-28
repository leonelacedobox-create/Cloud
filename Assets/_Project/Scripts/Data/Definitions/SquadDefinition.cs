using System.Collections.Generic;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de escuadra de la guarnición (0.0.42).</summary>
    public enum SquadKind : byte
    {
        Rifle = 0,
        MachineGun = 1,
        HeavyMachineGun = 2,
        AntiTank = 3,
        Mortar = 4,
    }

    /// <summary>Función de un hombre dentro de su escuadra.</summary>
    public enum CrewRole : byte
    {
        /// <summary>Jefe de escuadra, de equipo o de pieza.</summary>
        Leader = 0,
        Rifleman = 1,
        Marksman = 2,

        /// <summary>Tirador o apuntador del arma de la escuadra.</summary>
        Gunner = 3,

        /// <summary>Cargador o proveedor del arma: sin él el fuego es discontinuo.</summary>
        Loader = 4,

        /// <summary>Portador de munición.</summary>
        Bearer = 5,
    }

    /// <summary>Plaza de una función en la plantilla de la escuadra ("CARGADOR" ×1).</summary>
    public sealed class CrewSlotDefinition
    {
        public CrewRole Role { get; internal set; }

        public string Name { get; internal set; }

        public int Count { get; internal set; }

        /// <summary>Empleo de plantilla de la plaza: tope del ascenso en campaña (0.0.43).</summary>
        public RankDefinition Rank { get; internal set; }

        public int Index { get; internal set; }
    }

    /// <summary>
    /// Escuadra tipo (squads.json, 0.0.42): plantilla por funciones, arma y calibre, eficacia contra
    /// grupos corrientes y contra masas, fuego indirecto, penalización cuando falta el tirador o el
    /// cargador, y lo que cuesta formarla (reemplazos, material de Base Central y horas).
    /// </summary>
    public sealed class SquadDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        /// <summary>Abreviatura en el indicativo ("FUS", "AMT").</summary>
        public string Short { get; internal set; }

        public SquadKind Kind { get; internal set; }

        /// <summary>Arma de la escuadra ("AMETRALLADORA MEDIA 7.62 SOBRE TRÍPODE").</summary>
        public string Weapon { get; internal set; }

        public CaliberDefinition Caliber { get; internal set; }

        public IReadOnlyList<CrewSlotDefinition> Crew { get; internal set; }

        /// <summary>Hombres de plantilla.</summary>
        public int Men { get; internal set; }

        /// <summary>Plaza de cada hombre de la plantilla, en orden (longitud <see cref="Men"/>).</summary>
        public IReadOnlyList<CrewSlotDefinition> Slots { get; internal set; }

        /// <summary>Eficacia contra grupos corrientes con la plantilla completa (0–1).</summary>
        public double Firepower { get; internal set; }

        /// <summary>Eficacia contra masas de quince o más (0–1).</summary>
        public double MassFire { get; internal set; }

        /// <summary>Fuego contra acorazados (0.0.44): el que bate a los infectados de tejido endurecido.</summary>
        public double ArmorFire { get; internal set; }

        /// <summary>Fuego indirecto: apoya todos los accesos del sector desde su asentamiento.</summary>
        public bool Indirect { get; internal set; }

        /// <summary>Dotación a mano del arma principal, en disparos (0.0.45).</summary>
        public int AmmoLoad { get; internal set; }

        /// <summary>Disparos de una ráfaga (o salva) del arma principal de la escuadra.</summary>
        public int Burst { get; internal set; }

        /// <summary>Disparos por hora de fuego de posición en vigilancia normal (hostigamiento, barrido, comprobación).</summary>
        public double WatchRounds { get; internal set; }

        /// <summary>Fracción del fuego que conserva sin munición del arma principal, con el arma personal (0: se silencia).</summary>
        public double DryFire { get; internal set; }

        /// <summary>Solo dispara contra masas y acorazados (contracarro).</summary>
        public bool HeavyOnly { get; internal set; }

        /// <summary>Calibre del arma personal de la dotación (null si no lleva).</summary>
        public CaliberDefinition Sidearm { get; internal set; }

        /// <summary>Dotación a mano del arma personal, en disparos.</summary>
        public int SideLoad { get; internal set; }

        /// <summary>Disparos de una ráfaga del arma personal.</summary>
        public int SideBurst { get; internal set; }

        /// <summary>Eficacia del arma servida por un solo hombre (falta el tirador o el cargador).</summary>
        public double CrewPenalty { get; internal set; }

        /// <summary>Material de Base Central para formarla (armamento y equipo).</summary>
        public ItemBundle FormCost { get; internal set; } = ItemBundle.Empty;

        /// <summary>Horas de formación e instrucción en Base Central.</summary>
        public double FormHours { get; internal set; }

        public string Unlock { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        public int Index { get; internal set; }

        /// <summary>Equipo de arma: tirador y cargador.</summary>
        public bool WeaponTeam => Kind != SquadKind.Rifle;

        public int CountOf(CrewRole role)
        {
            int n = 0;
            for (int i = 0; i < Crew.Count; i++) if (Crew[i].Role == role) n += Crew[i].Count;
            return n;
        }

        public override string ToString() => Id;
    }

    /// <summary>Escuadra de la guarnición inicial de un sector y su puesto (perimeter.json, 0.0.42).</summary>
    public sealed class GarrisonPostDefinition
    {
        public SquadDefinition Squad { get; internal set; }

        /// <summary>Acceso que guarnece; null para el fuego indirecto (asentamiento del sector).</summary>
        public ApproachDefinition Approach { get; internal set; }

        public int Index { get; internal set; }
    }
}
