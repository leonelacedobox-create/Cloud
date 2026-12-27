using Retaguardia.Combat.Perimeter;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Combat.Garrison
{
    /// <summary>Situación de una escuadra de la guarnición (0.0.42).</summary>
    public enum SquadStatus : byte
    {
        /// <summary>Instrucción y equipo en Base Central.</summary>
        Forming = 0,

        /// <summary>En marcha hacia el sector o hacia otro acceso del sector.</summary>
        Moving = 1,

        /// <summary>En su puesto.</summary>
        Posted = 2,

        /// <summary>Replegándose a Base Central para su disolución.</summary>
        Withdrawing = 3,
    }

    /// <summary>Situación de un hombre de la guarnición.</summary>
    public enum SoldierStatus : byte
    {
        /// <summary>En la reserva de reemplazos de Base Central.</summary>
        Reserve = 0,

        /// <summary>Apto, con su escuadra.</summary>
        Fit = 1,

        /// <summary>En camino a su escuadra (reemplazo o herido recuperado).</summary>
        InTransit = 2,

        /// <summary>Herido leve en el puesto de socorro; vuelve al recibir el alta.</summary>
        Wounded = 3,
    }

    /// <summary>
    /// Hombre de la guarnición (0.0.42): número de filiación, situación, escuadra y plaza. Un herido
    /// conserva su plaza hasta que la cubre un reemplazo; entonces recibe el alta en la reserva.
    /// </summary>
    public sealed class Soldier
    {
        internal Soldier(int serial)
        {
            Serial = serial;
        }

        /// <summary>Número de filiación, único en la campaña.</summary>
        public int Serial { get; }

        public SoldierStatus Status { get; internal set; }

        /// <summary>Escuadra cuya plaza ocupa (null en la reserva o con la plaza ya cubierta).</summary>
        public Squad Squad { get; internal set; }

        public int Slot { get; internal set; } = -1;

        /// <summary>Minuto de llegada a la escuadra o de alta del herido.</summary>
        public long Due { get; internal set; }

        /// <summary>Herido recuperado que vuelve a su escuadra (no es un reemplazo).</summary>
        public bool Returning { get; internal set; }

        /// <summary>Plaza de la plantilla que ocupa, o null.</summary>
        public CrewSlotDefinition Post => Squad != null && Slot >= 0 && Slot < Squad.Definition.Men ? Squad.Definition.Slots[Slot] : null;
    }

    /// <summary>
    /// Escuadra de la guarnición de un sector (0.0.42): plantilla por plazas, puesto en un acceso (o
    /// en el asentamiento del sector si hace fuego indirecto), situación y eficacia según los hombres
    /// en posición. Un equipo de arma sin tirador o sin cargador tira a ráfagas cortas; sin ninguno de
    /// los dos, otro hombre sirve el arma con fuego discontinuo.
    /// </summary>
    public sealed class Squad
    {
        internal Squad(int id, SquadDefinition definition, FrontSector sector, int number)
        {
            Id = id;
            Definition = definition;
            Sector = sector;
            Number = number;
            Members = new Soldier[definition.Men];
            Callsign = definition.Short + "-" + number + "/" + sector.Callsign;
        }

        public int Id { get; }

        public SquadDefinition Definition { get; }

        public FrontSector Sector { get; }

        /// <summary>Número de la escuadra en su sector.</summary>
        public int Number { get; }

        /// <summary>Indicativo de radio ("AMP-1/PN").</summary>
        public string Callsign { get; }

        /// <summary>Acceso que guarnece; null para el fuego indirecto.</summary>
        public FrontApproach Post { get; internal set; }

        public SquadStatus Status { get; internal set; }

        /// <summary>Minutos que faltan para terminar la formación, la marcha o el repliegue.</summary>
        public double Remaining { get; internal set; }

        internal Soldier[] Members { get; }

        public Soldier MemberAt(int slot) => slot >= 0 && slot < Members.Length ? Members[slot] : null;

        /// <summary>Hombres aptos con la escuadra.</summary>
        public int Present { get; private set; }

        /// <summary>Hombres aptos en el puesto (0 si la escuadra no está en posición).</summary>
        public int InPosition { get; private set; }

        /// <summary>Plazas sin cubrir: vacantes por baja o retenidas por un herido.</summary>
        public int Absent { get; private set; }

        /// <summary>Hombres en camino a la escuadra.</summary>
        public int Inbound { get; private set; }

        /// <summary>Plazas retenidas por heridos en el puesto de socorro.</summary>
        public int WoundedHeld { get; private set; }

        /// <summary>Eficacia por los hombres en posición (0–1).</summary>
        public double Manning { get; private set; }

        /// <summary>Eficacia contra grupos corrientes (0–1).</summary>
        public double Effective { get; private set; }

        /// <summary>Eficacia contra masas (0–1).</summary>
        public double MassEffective { get; private set; }

        /// <summary>El equipo de arma ha perdido tirador y cargador (aviso emitido).</summary>
        public bool Silenced { get; internal set; }

        /// <summary>La escuadra se ha quedado sin hombres en posición (aviso emitido).</summary>
        public bool Emptied { get; internal set; }

        public int Killed { get; internal set; }

        public int Wounded { get; internal set; }

        public bool HasGunner { get; private set; }

        public bool HasLoader { get; private set; }

        public bool HasLeader { get; private set; }

        public bool IsIndirect => Definition.Indirect;

        public bool IsComplete => Absent == 0 && Inbound == 0;

        /// <summary>Recalcula la presencia y la eficacia. Sin asignaciones.</summary>
        internal void Evaluate()
        {
            SquadDefinition def = Definition;
            int present = 0, absent = 0, inbound = 0, held = 0, others = 0, othersPresent = 0;
            bool leaderSlot = false, leader = false, gunner = false, loader = false;
            for (int i = 0; i < Members.Length; i++)
            {
                Soldier m = Members[i];
                bool fit = m != null && m.Status == SoldierStatus.Fit;
                if (fit) present++;
                else if (m == null) absent++;
                else if (m.Status == SoldierStatus.InTransit) inbound++;
                else
                {
                    absent++;
                    held++;
                }

                switch (def.Slots[i].Role)
                {
                    case CrewRole.Leader:
                        leaderSlot = true;
                        leader |= fit;
                        break;
                    case CrewRole.Gunner:
                        gunner |= fit;
                        break;
                    case CrewRole.Loader:
                        loader |= fit;
                        break;
                    default:
                        others++;
                        if (fit) othersPresent++;
                        break;
                }
            }

            Present = present;
            Absent = absent;
            Inbound = inbound;
            WoundedHeld = held;
            HasGunner = gunner;
            HasLoader = loader;
            HasLeader = leader;
            if (present > 0) Emptied = false;
            if (gunner || loader) Silenced = false;
            bool posted = Status == SquadStatus.Posted;
            InPosition = posted ? present : 0;
            double manning = 0;
            if (posted && present > 0)
            {
                double lead = leaderSlot && !leader ? 0.85 : 1;
                if (!def.WeaponTeam) manning = lead * present / def.Men;
                else
                {
                    double weapon = gunner && loader ? 1 : gunner || loader ? def.CrewPenalty : def.CrewPenalty * 0.5;
                    double support = others > 0 ? 0.8 + 0.2 * othersPresent / others : 1;
                    manning = lead * weapon * support;
                }
            }

            Manning = manning;
            Effective = def.Firepower * manning;
            MassEffective = def.MassFire * manning;
        }

        public override string ToString() => Callsign;
    }
}
