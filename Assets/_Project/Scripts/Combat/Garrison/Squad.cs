using System.Text;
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

        /// <summary>Asaltando un sector caído con su fuerza de recaptura (0.0.47).</summary>
        Assaulting = 4,

        /// <summary>En descanso en la retaguardia del sector, fuera de su puesto (0.0.50).</summary>
        Resting = 5,
    }

    /// <summary>Estado de la munición del arma principal de una escuadra (0.0.45).</summary>
    public enum AmmoStatus : byte
    {
        /// <summary>Dotación suficiente: fuego normal.</summary>
        Normal = 0,

        /// <summary>Por debajo de la cuarta parte de la dotación: fuego racionado.</summary>
        Scarce = 1,

        /// <summary>Sin munición para una ráfaga del arma principal: armas cortas o silencio.</summary>
        Dry = 2,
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

    /// <summary>Veteranía de un hombre según su experiencia de combate (0.0.43).</summary>
    public enum Veterancy : byte
    {
        /// <summary>Sin fogueo: rinde un 10 % menos.</summary>
        Novice = 0,

        Seasoned = 1,

        /// <summary>Veterano: rinde un 10 % más.</summary>
        Veteran = 2,
    }

    /// <summary>
    /// Hombre de la guarnición: número de filiación, situación, escuadra y plaza (0.0.42); nombre,
    /// empleo, experiencia de combate y combates a corta distancia (0.0.43). Un herido conserva su
    /// plaza hasta que la cubre un reemplazo; entonces recibe el alta en la reserva.
    /// </summary>
    public sealed class Soldier
    {
        /// <summary>Experiencia a partir de la cual un hombre está fogueado.</summary>
        public const double SeasonedAt = 4;

        /// <summary>Experiencia a partir de la cual un hombre es veterano.</summary>
        public const double VeteranAt = 15;

        private RankDefinition _rank;
        private string _name = string.Empty;

        internal Soldier(int serial, string given, string surname, string surname2, RankDefinition rank)
        {
            Serial = serial;
            Given = given ?? string.Empty;
            Surname = surname ?? string.Empty;
            Surname2 = surname2 ?? string.Empty;
            Rank = rank;
        }

        /// <summary>Número de filiación, único en la campaña.</summary>
        public int Serial { get; }

        public string Given { get; }

        public string Surname { get; }

        public string Surname2 { get; }

        /// <summary>Empleo actual.</summary>
        public RankDefinition Rank
        {
            get => _rank;
            internal set
            {
                _rank = value;
                _name = Compose(value, Surname, Surname2, Given);
            }
        }

        /// <summary>Empleo y nombre en formato de parte ("SGTO. MARTÍN LÓPEZ, A.").</summary>
        public string Name => _name;

        /// <summary>Nombre completo sin empleo ("ANTONIO MARTÍN LÓPEZ").</summary>
        public string FullName => Given + " " + Surname + " " + Surname2;

        /// <summary>Experiencia de combate acumulada (contactos y jornadas en línea).</summary>
        public double Experience { get; internal set; }

        /// <summary>Combates a corta distancia o infiltraciones en los que ha estado en posición.</summary>
        public int Engagements { get; internal set; }

        public Veterancy Veterancy => VeterancyOf(Experience);

        public static Veterancy VeterancyOf(double experience) => experience >= VeteranAt ? Veterancy.Veteran : experience >= SeasonedAt ? Veterancy.Seasoned : Veterancy.Novice;

        /// <summary>Rendimiento por veteranía: novato ×0.9, fogueado ×1, veterano ×1.1.</summary>
        public static double Factor(Veterancy v) => v == Veterancy.Veteran ? 1.1 : v == Veterancy.Seasoned ? 1.0 : 0.9;

        public static string VeterancyText(Veterancy v) => v == Veterancy.Veteran ? "VETERANO" : v == Veterancy.Seasoned ? "FOGUEADO" : "NOVATO";

        public static string Compose(RankDefinition rank, string surname, string surname2, string given)
        {
            var sb = new StringBuilder(40);
            if (rank != null) sb.Append(rank.Short).Append(' ');
            sb.Append(surname);
            if (surname2.Length > 0) sb.Append(' ').Append(surname2);
            if (given.Length > 0) sb.Append(", ").Append(given[0]).Append('.');
            return sb.ToString();
        }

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
            Rounds = definition.AmmoLoad;
            SideRounds = definition.SideLoad;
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

        /// <summary>Fuego contra acorazados efectivo (0.0.44).</summary>
        public double ArmorEffective { get; private set; }

        /// <summary>Disparos del arma principal a mano (0.0.45).</summary>
        public int Rounds { get; internal set; }

        /// <summary>Disparos del arma personal de la dotación a mano.</summary>
        public int SideRounds { get; internal set; }

        /// <summary>Fracción de disparo de fuego de posición pendiente (se gastan disparos enteros).</summary>
        public double WatchDebt { get; internal set; }

        /// <summary>
        /// Repliegue bajo presión tras la caída del sector (0.0.46): la escuadra abandona su arma de
        /// dotación y su material, que no vuelven al parque.
        /// </summary>
        public bool Abandoned { get; internal set; }

        /// <summary>
        /// Operación de recaptura a la que pertenece la escuadra (0.0.47; 0 si ninguna). Mientras dura,
        /// la operación lleva su alistamiento, su marcha y su asalto, y la escuadra no admite órdenes.
        /// </summary>
        public int Operation { get; internal set; }

        /// <summary>La escuadra va con una fuerza de recaptura y aún no ha quedado de guarnición ni de vuelta.</summary>
        public bool InOperation => Operation != 0 && Status != SquadStatus.Withdrawing;

        /// <summary>Puntos de fatiga (0.0.50): de 0 (descansada) a 100 (al límite).</summary>
        public double Fatigue { get; internal set; }

        /// <summary>Nivel de fatiga vigente, con histéresis.</summary>
        public FatigueLevel FatigueLevel { get; internal set; }

        /// <summary>Fuego que conserva la escuadra por su fatiga (1 sin efecto).</summary>
        public double FatigueFire { get; internal set; } = 1;

        /// <summary>Munición gastada por el mismo fuego por su fatiga (1 sin efecto).</summary>
        public double FatigueAmmo { get; internal set; } = 1;

        /// <summary>Multiplicador de las bajas en contacto por su fatiga (1 sin efecto).</summary>
        public double FatigueRisk { get; internal set; } = 1;

        /// <summary>Moral de una escuadra recién formada sin catálogo de moral (0.0.58).</summary>
        public const double DefaultMorale = 60;

        /// <summary>Moral operativa de la escuadra en puntos (0–100, 0.0.58).</summary>
        public double Morale { get; internal set; } = DefaultMorale;

        /// <summary>Nivel de moral con su histéresis.</summary>
        public MoraleLevel MoraleLevel { get; internal set; } = MoraleLevel.Steady;

        /// <summary>Objetivo de moral de la última revisión horaria (hacia el que tiende la moral).</summary>
        public double MoraleTarget { get; internal set; } = DefaultMorale;

        /// <summary>Golpes acumulados por las bajas propias y del sector: restan del objetivo y pierden peso con el tiempo.</summary>
        public double Shock { get; internal set; }

        /// <summary>Alivios acumulados por las hordas rechazadas en el sector: suman al objetivo y pierden peso con el tiempo.</summary>
        public double Lift { get; internal set; }

        /// <summary>Minuto de campaña hasta el que dura el último rancho caliente servido (−1 sin rancho).</summary>
        public long MealUntil { get; internal set; } = -1;

        /// <summary>Parte servida del último rancho caliente (0–1).</summary>
        public double MealShare { get; internal set; }

        /// <summary>Factor de la moral sobre el fuego.</summary>
        public double MoraleFire { get; internal set; } = 1;

        /// <summary>Factor de la moral sobre las bajas en los contactos.</summary>
        public double MoraleRisk { get; internal set; } = 1;

        /// <summary>Minuto desde el que está en línea sin descanso (−1 en descanso o sin medir).</summary>
        public long LineSince { get; internal set; } = -1;

        /// <summary>Contactos recibidos en línea desde su último descanso.</summary>
        public int LineContacts { get; internal set; }

        /// <summary>Minuto en que empezó su descanso (−1 si no descansa).</summary>
        public long RestSince { get; internal set; } = -1;

        /// <summary>Escuadra a la que va a relevar en su puesto (0 si ninguna).</summary>
        public int Relieving { get; internal set; }

        /// <summary>Hombres caídos por agotamiento desde su formación.</summary>
        public int Collapsed { get; internal set; }

        /// <summary>En el sector: en su puesto o en descanso en la retaguardia del sector.</summary>
        public bool InSector => Status == SquadStatus.Posted || Status == SquadStatus.Resting;

        /// <summary>Cajas del arma principal pedidas y no servidas, ya anotadas como desatendidas (0.0.45).</summary>
        public int Owed { get; internal set; }

        /// <summary>Cajas del arma personal pedidas y no servidas, ya anotadas como desatendidas.</summary>
        public int SideOwed { get; internal set; }

        /// <summary>Estado de la munición del arma principal.</summary>
        public AmmoStatus Ammo => AmmoOf(Definition, Rounds);

        /// <summary>Último estado de munición del que se dio parte.</summary>
        public AmmoStatus AmmoReported { get; internal set; }

        /// <summary>Multiplicador del fuego contra masas y acorazados por la munición (1 normal, racionado o el de las armas cortas).</summary>
        public double AmmoFactor { get; private set; } = 1;

        /// <summary>Multiplicador del fuego contra grupos corrientes por la munición (el contracarro tira con el arma personal).</summary>
        public double LightFactor { get; private set; } = 1;

        /// <summary>Clave del estado de munición que pesa en el fuego: arma principal y arma personal.</summary>
        internal int AmmoKey => (int)Ammo * 2 + (Definition.Sidearm != null && SideRounds >= Definition.SideBurst ? 1 : 0);

        private int _evaluatedKey = -1;

        /// <summary>La munición ha cambiado el fuego desde el último cálculo.</summary>
        internal bool AmmoStale => AmmoKey != _evaluatedKey;

        /// <summary>Sin munición del arma principal, la dotación sigue con el arma personal.</summary>
        public bool SidearmOnly => Ammo == AmmoStatus.Dry && Definition.Sidearm != null && SideRounds >= Definition.SideBurst;

        /// <summary>Cuarta parte de la dotación por debajo de la cual la munición es escasa.</summary>
        public const double ScarceShare = 0.25;

        /// <summary>Fuego que conserva una escuadra con la munición racionada.</summary>
        public const double Rationed = 0.75;

        public static AmmoStatus AmmoOf(SquadDefinition def, int rounds)
        {
            if (rounds < def.Burst) return AmmoStatus.Dry;
            return rounds < def.AmmoLoad * ScarceShare ? AmmoStatus.Scarce : AmmoStatus.Normal;
        }

        /// <summary>El equipo de arma ha perdido tirador y cargador (aviso emitido).</summary>
        public bool Silenced { get; internal set; }

        /// <summary>La escuadra se ha quedado sin hombres en posición (aviso emitido).</summary>
        public bool Emptied { get; internal set; }

        public int Killed { get; internal set; }

        public int Wounded { get; internal set; }

        public bool HasGunner { get; private set; }

        public bool HasLoader { get; private set; }

        public bool HasLeader { get; private set; }

        /// <summary>Quien manda la escuadra: su jefe apto, o el de más empleo con mando accidental; null sin mando.</summary>
        public Soldier Commander { get; private set; }

        /// <summary>La escuadra está al mando de quien no es su jefe titular con empleo de plantilla.</summary>
        public bool ActingCommand { get; private set; }

        /// <summary>El jefe manda con un empleo inferior al de la plaza (un cabo primero en plaza de sargento): rinde igual, pero la junta lo propone para el ascenso.</summary>
        public bool UnderRanked { get; private set; }

        /// <summary>Rendimiento medio por la veteranía de los hombres presentes (0.9–1.1).</summary>
        public double VeteranFactor { get; private set; } = 1;

        /// <summary>Hombres presentes por veteranía (novatos, fogueados, veteranos).</summary>
        public int Novices { get; private set; }

        public int Seasoned { get; private set; }

        public int Veterans { get; private set; }

        /// <summary>Rendimiento con mando accidental o con un jefe sin empleo de mando.</summary>
        public const double ActingLead = 0.93;

        /// <summary>Rendimiento sin nadie que mande la escuadra.</summary>
        public const double NoLead = 0.85;

        public bool IsIndirect => Definition.Indirect;

        public bool IsComplete => Absent == 0 && Inbound == 0;

        /// <summary>Recalcula la presencia y la eficacia. Sin asignaciones.</summary>
        internal void Evaluate()
        {
            SquadDefinition def = Definition;
            int present = 0, absent = 0, inbound = 0, held = 0, others = 0, othersPresent = 0, novices = 0, seasoned = 0, veterans = 0;
            bool leaderSlot = false, leader = false, gunner = false, loader = false;
            Soldier chief = null, acting = null;
            int leaderIndex = -1;
            double vet = 0;
            for (int i = 0; i < Members.Length; i++)
            {
                Soldier m = Members[i];
                bool fit = m != null && m.Status == SoldierStatus.Fit;
                if (fit)
                {
                    present++;
                    Veterancy v = m.Veterancy;
                    vet += Soldier.Factor(v);
                    if (v == Veterancy.Veteran) veterans++;
                    else if (v == Veterancy.Seasoned) seasoned++;
                    else novices++;
                    if (def.Slots[i].Role == CrewRole.Leader) chief = m;
                    else if (m.Rank != null && m.Rank.Command && (acting == null || Senior(m, acting))) acting = m;
                }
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
                        leaderIndex = i;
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
            Novices = novices;
            Seasoned = seasoned;
            Veterans = veterans;
            VeteranFactor = present > 0 ? vet / present : 1;
            bool chiefCommands = chief != null && chief.Rank != null && chief.Rank.Command;
            Commander = chiefCommands ? chief : acting ?? chief;
            ActingCommand = Commander != null && leaderIndex >= 0 && !chiefCommands;
            UnderRanked = chiefCommands && def.Slots[leaderIndex].Rank != null && chief.Rank.Grade < def.Slots[leaderIndex].Rank.Grade;
            if (present > 0) Emptied = false;
            if (gunner || loader) Silenced = false;
            bool posted = Status == SquadStatus.Posted;
            InPosition = posted ? present : 0;
            double manning = 0;
            if (posted && present > 0)
            {
                double lead = !leaderSlot ? 1 : chiefCommands ? 1 : Commander != null && Commander.Rank != null && Commander.Rank.Command ? ActingLead : chief != null ? ActingLead : NoLead;
                if (!def.WeaponTeam) manning = lead * present / def.Men;
                else
                {
                    double weapon = gunner && loader ? 1 : gunner || loader ? def.CrewPenalty : def.CrewPenalty * 0.5;
                    double support = others > 0 ? 0.8 + 0.2 * othersPresent / others : 1;
                    manning = lead * weapon * support;
                }
            }

            Manning = manning;
            AmmoStatus ammo = Ammo;
            bool side = def.Sidearm != null && SideRounds >= def.SideBurst;
            double heavy = ammo == AmmoStatus.Normal ? 1 : ammo == AmmoStatus.Scarce ? Rationed : side ? def.DryFire : 0;
            // El contracarro reserva sus cohetes para masas y acorazados: contra grupos corrientes tira con el arma personal.
            double light = def.HeavyOnly ? (def.Sidearm == null || side ? 1 : 0) : heavy;
            AmmoFactor = heavy;
            LightFactor = light;
            _evaluatedKey = AmmoKey;
            // La fatiga (0.0.50) quita precisión: menos fuego por el mismo tiempo en el arma.
            // La moral (0.0.58) también: menos decisión en el puesto, menos fuego útil.
            double tired = FatigueFire * MoraleFire;
            Effective = def.Firepower * manning * VeteranFactor * light * tired;
            MassEffective = def.MassFire * manning * VeteranFactor * heavy * tired;
            ArmorEffective = def.ArmorFire * manning * VeteranFactor * heavy * tired;
        }

        /// <summary>Precedencia en el mando: más empleo, después más experiencia y, a igualdad, menor filiación.</summary>
        public static bool Senior(Soldier a, Soldier b)
        {
            int ga = a.Rank != null ? a.Rank.Grade : 0, gb = b.Rank != null ? b.Rank.Grade : 0;
            if (ga != gb) return ga > gb;
            if (a.Experience != b.Experience) return a.Experience > b.Experience;
            return a.Serial < b.Serial;
        }

        public override string ToString() => Callsign;
    }
}
