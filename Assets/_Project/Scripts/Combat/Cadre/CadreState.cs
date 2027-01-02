using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Garrison;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Data;
using Retaguardia.Data.Items;
using Retaguardia.Economy.Personnel;

namespace Retaguardia.Combat.Cadre
{
    /// <summary>Suerte de un hombre del cuadro en la campaña en curso.</summary>
    public enum CadreFate : byte
    {
        /// <summary>En su plaza, en camino o herido leve: sigue en el cuadro.</summary>
        Serving = 0,

        /// <summary>Muerto en combate.</summary>
        Fallen = 1,

        /// <summary>Evacuado a retaguardia con heridas graves: sale del cuadro.</summary>
        Evacuated = 2,

        /// <summary>Baja en su oficio o fuera de la relación por otra causa.</summary>
        Discharged = 3,
    }

    /// <summary>Resultado de una designación para el cuadro.</summary>
    public enum CadreResult : byte
    {
        Ok = 0,
        NotConfigured = 1,
        Unknown = 2,
        BelowMinimum = 3,
        Full = 4,
        TradeFull = 5,
    }

    /// <summary>
    /// Hombre del cuadro de veteranos incorporado en esta campaña: el que pasó con el repliegue y relevó en el
    /// sitio a un hombre de la dotación inicial, con su hoja de servicio y su suerte.
    /// </summary>
    public sealed class CadreMember
    {
        public CadreKind Kind { get; internal set; }

        /// <summary>Filiación en esta campaña (la del hombre al que relevó).</summary>
        public int Serial { get; internal set; }

        public string Given { get; internal set; } = string.Empty;
        public string Surname { get; internal set; } = string.Empty;
        public string Surname2 { get; internal set; } = string.Empty;

        /// <summary>Nombre en formato de parte al incorporarse.</summary>
        public string Name { get; internal set; } = string.Empty;

        /// <summary>Plaza (frente) u oficio (retaguardia) al incorporarse.</summary>
        public string Post { get; internal set; } = string.Empty;

        /// <summary>Hombre de la dotación inicial al que relevó.</summary>
        public string Relieved { get; internal set; } = string.Empty;

        /// <summary>Campañas de servicio contando esta.</summary>
        public int Campaigns { get; internal set; } = 1;

        /// <summary>Campaña en la que entró en el cuadro por primera vez.</summary>
        public int FirstCampaign { get; internal set; } = 1;

        /// <summary>Experiencia con la que abrió la campaña (puntos de combate o días de oficio).</summary>
        public double Experience { get; internal set; }

        /// <summary>Oficio (retaguardia).</summary>
        public RearTrade Trade { get; internal set; }

        public CadreFate Fate { get; internal set; }

        /// <summary>Minuto de la baja, o −1.</summary>
        public long FateAt { get; internal set; } = -1;

        /// <summary>Lugar o causa de la baja.</summary>
        public string FatePlace { get; internal set; } = string.Empty;

        public bool InCadre => Fate == CadreFate.Serving;
    }

    /// <summary>Hombre de la propuesta del cuadro para el repliegue.</summary>
    public sealed class CadreCandidate
    {
        public CadreKind Kind { get; internal set; }
        public int Serial { get; internal set; }
        public string Name { get; internal set; } = string.Empty;

        /// <summary>Plaza y escuadra, u oficio y grado.</summary>
        public string Detail { get; internal set; } = string.Empty;

        /// <summary>Experiencia actual (puntos de combate o días de oficio).</summary>
        public double Experience { get; internal set; }

        /// <summary>Experiencia con la que abriría la campaña siguiente.</summary>
        public double Carried { get; internal set; }

        public int Engagements { get; internal set; }

        /// <summary>Campañas de servicio contando esta.</summary>
        public int Campaigns { get; internal set; } = 1;

        public bool Designated { get; internal set; }

        /// <summary>Dentro de las plazas: pasaría con el repliegue.</summary>
        public bool Selected { get; internal set; }

        public RearTrade Trade { get; internal set; }

        /// <summary>Herido leve en el puesto de socorro.</summary>
        public bool Wounded { get; internal set; }

        public Soldier Soldier { get; internal set; }
        public RearStaffMember Staff { get; internal set; }
    }

    /// <summary>Caído del cuadro de veteranos: pasa de campaña en campaña en la relación.</summary>
    public sealed class CadreFallen
    {
        public string Name { get; internal set; } = string.Empty;
        public string Post { get; internal set; } = string.Empty;
        public int Campaign { get; internal set; }
        public int Campaigns { get; internal set; }
        public long Minute { get; internal set; }
        public string Place { get; internal set; } = string.Empty;
    }

    public sealed class CadreEntry
    {
        public long Minute { get; internal set; }
        public string Text { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// Cuadro de veteranos entre campañas (0.0.63), en C# puro. Durante la campaña lleva la propuesta del cuadro:
    /// los hombres de la guarnición con experiencia de veterano y el efectivo más antiguo de cada oficio de
    /// retaguardia, primero los que el mando designa y después por experiencia, hasta las plazas de cadre.json
    /// (más las de las mejoras). En el repliegue la propuesta pasa como legado con el nombre, el empleo, la hoja
    /// de servicio y la experiencia que se conserva; al abrir la campaña siguiente cada veterano releva en el
    /// sitio, antes del primer ciclo, al hombre de la dotación inicial de menos experiencia de una plaza de jefe,
    /// de tirador o del resto (o de la reserva), y cada maestro al titular de menos experiencia de su oficio. Los
    /// relevos no tiran dados. Lleva también la suerte de los incorporados y la relación de caídos del cuadro.
    /// </summary>
    public sealed class CadreState : IStateHashContributor, ISaveParticipant, ILegacyParticipant
    {
        public const string Callsign = "SECCIÓN DE PERSONAL";
        public const int MaxJournal = 12;
        public const int MaxMemorial = 12;

        /// <summary>Entradas del legado que se leen de cada clase como mucho.</summary>
        public const int MaxEntries = 24;

        private readonly ModifierRegistry _modifiers;
        private readonly List<CadreMember> _members = new List<CadreMember>();
        private readonly List<int> _frontDesignated = new List<int>();
        private readonly List<int> _rearDesignated = new List<int>();
        private readonly List<CadreFallen> _memorial = new List<CadreFallen>();
        private readonly List<CadreEntry> _journal = new List<CadreEntry>();
        private readonly int[] _perTrade = new int[16];

        // Orden de mérito y destino de cada candidato sin asignar (0.0.94): el delegado se crea una vez y el destino se
        // compone en un búfer.
        private static readonly Comparison<CadreCandidate> MeritOrder = Merit;
        private readonly TextComposer _detail = new TextComposer(64);

        public CadreState(GameCatalog catalog, GarrisonState garrison, RearPersonnelState rear = null, ModifierRegistry modifiers = null)
        {
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            Garrison = garrison;
            RearStaff = rear != null && rear.Configured ? rear : null;
            _modifiers = modifiers;
        }

        public GameCatalog Catalog { get; }

        public GarrisonState Garrison { get; }

        public RearPersonnelState RearStaff { get; }

        public CadreDefinition Front => Garrison != null ? Catalog.CadreFront : null;

        public CadreDefinition Rear => RearStaff != null ? Catalog.CadreRear : null;

        public bool Configured => Front != null || Rear != null;

        /// <summary>Campaña en curso (1 en la primera; la del legado más uno).</summary>
        public int Campaign { get; internal set; } = 1;

        public bool Announced { get; internal set; }

        public long Now { get; internal set; } = -1;

        /// <summary>Parte de cuadro cubierto ya dado en esta campaña.</summary>
        public bool FullReported { get; internal set; }

        /// <summary>Bajas definitivas de la guarnición en la última comprobación.</summary>
        public int CheckedLosses { get; internal set; } = -1;

        /// <summary>Veteranos del frente incorporados al abrir esta campaña.</summary>
        public int InductedFront { get; internal set; }

        /// <summary>Maestros incorporados al abrir esta campaña.</summary>
        public int InductedRear { get; internal set; }

        /// <summary>Hombres que han pasado con el repliegue en todas las campañas (contando cada paso).</summary>
        public int TotalCarried { get; internal set; }

        /// <summary>Caídos del cuadro en todas las campañas.</summary>
        public int TotalFallen { get; internal set; }

        /// <summary>Bajas del cuadro en esta campaña (caídos, evacuados y otras).</summary>
        public int CampaignLosses { get; internal set; }

        public int Revision { get; private set; }

        public IReadOnlyList<CadreMember> Members => _members;

        public IReadOnlyList<CadreFallen> Memorial => _memorial;

        public IReadOnlyList<CadreEntry> Journal => _journal;

        public IReadOnlyList<int> FrontDesignated => _frontDesignated;

        public IReadOnlyList<int> RearDesignated => _rearDesignated;

        internal void Touch() => Revision++;

        // ---------------------------------------------------------------- Plazas

        public int FrontCapacity => Capacity(Front, StatKeys.CadreFront);

        public int RearCapacity => Capacity(Rear, StatKeys.CadreRear);

        public int CapacityOf(CadreKind kind) => kind == CadreKind.Front ? FrontCapacity : RearCapacity;

        public CadreDefinition DefinitionOf(CadreKind kind) => kind == CadreKind.Front ? Front : Rear;

        private int Capacity(CadreDefinition d, string stat)
        {
            if (d == null) return 0;
            double value = _modifiers != null ? _modifiers.Apply(stat, d.Capacity) : d.Capacity;
            return Math.Max(0, Math.Min(24, (int)Math.Round(value, MidpointRounding.AwayFromZero)));
        }

        /// <summary>Experiencia mínima expresada en la unidad del cuadro (puntos o días).</summary>
        public static string Unit(CadreKind kind) => kind == CadreKind.Front ? "DE EXPERIENCIA" : "DÍAS EN SU OFICIO";

        // ---------------------------------------------------------------- Consultas

        public CadreMember MemberOf(CadreKind kind, int serial)
        {
            for (int i = 0; i < _members.Count; i++) if (_members[i].Kind == kind && _members[i].Serial == serial) return _members[i];
            return null;
        }

        public bool IsDesignated(CadreKind kind, int serial) => (kind == CadreKind.Front ? _frontDesignated : _rearDesignated).Contains(serial);

        /// <summary>Hombres del cuadro que siguen en él en esta campaña.</summary>
        public int Serving(CadreKind kind)
        {
            int n = 0;
            for (int i = 0; i < _members.Count; i++) if (_members[i].Kind == kind && _members[i].InCadre) n++;
            return n;
        }

        /// <summary>Hombres de la guarnición que alcanzan el mínimo del cuadro del frente.</summary>
        public int EligibleFront()
        {
            CadreDefinition d = Front;
            if (d == null) return 0;
            int n = 0;
            IReadOnlyList<Soldier> list = Garrison.Soldiers;
            for (int i = 0; i < list.Count; i++) if (list[i].Experience >= d.Minimum - 1e-9) n++;
            return n;
        }

        /// <summary>
        /// Propuesta del cuadro de una clase: los que alcanzan el mínimo, primero los designados y después por
        /// experiencia (a igualdad, por combates y filiación); los que caben en las plazas quedan seleccionados.
        /// En la retaguardia cada oficio aporta como mucho sus plazas por oficio.
        /// </summary>
        public void Proposal(CadreKind kind, List<CadreCandidate> into) => Fill(kind, into, null);

        /// <summary>
        /// La misma propuesta con los candidatos de <paramref name="pool"/> (0.0.94): cada hombre reutiliza el candidato que
        /// tuvo la vez anterior, que conserva la cadena de su destino si dice lo mismo; el que no lo tenía toma uno libre, y solo
        /// se crean candidatos cuando no queda ninguno. Los candidatos siguen siendo de la reserva: la próxima llamada con ella
        /// los reescribe.
        /// </summary>
        public void Proposal(CadreKind kind, List<CadreCandidate> into, List<CadreCandidate> pool)
        {
            if (pool == null) throw new ArgumentNullException(nameof(pool));
            Fill(kind, into, pool);
        }

        private void Fill(CadreKind kind, List<CadreCandidate> into, List<CadreCandidate> pool)
        {
            into.Clear();
            CadreDefinition d = DefinitionOf(kind);
            if (d == null) return;
            int n = 0;
            if (kind == CadreKind.Front)
            {
                IReadOnlyList<Soldier> list = Garrison.Soldiers;
                for (int i = 0; i < list.Count; i++)
                {
                    Soldier s = list[i];
                    if (s.Experience < d.Minimum - 1e-9) continue;
                    CadreMember m = MemberOf(CadreKind.Front, s.Serial);
                    CadreCandidate c = Take(pool, ref n, s.Serial);
                    c.Kind = kind;
                    c.Serial = s.Serial;
                    c.Name = s.Name;
                    c.Detail = AddPostOf(_detail.Begin(), s).Text(c.Detail);
                    c.Experience = s.Experience;
                    c.Carried = d.Carried(s.Experience);
                    c.Engagements = s.Engagements;
                    c.Campaigns = m != null && m.InCadre ? m.Campaigns : 1;
                    c.Designated = _frontDesignated.Contains(s.Serial);
                    c.Selected = false;
                    c.Trade = default(RearTrade);
                    c.Wounded = s.Status == SoldierStatus.Wounded;
                    c.Soldier = s;
                    c.Staff = null;
                    into.Add(c);
                }
            }
            else
            {
                IReadOnlyList<RearStaffMember> list = RearStaff.Staff;
                for (int i = 0; i < list.Count; i++)
                {
                    RearStaffMember s = list[i];
                    if (s.ExperienceDays < d.Minimum - 1e-9) continue;
                    CadreMember m = MemberOf(CadreKind.Rear, s.Serial);
                    CadreCandidate c = Take(pool, ref n, s.Serial);
                    c.Kind = kind;
                    c.Serial = s.Serial;
                    c.Name = s.Name;
                    c.Detail = _detail.Begin().Add(TradeName(s.Trade)).Add(" · ").Add(RearStaff.GradeName(s.Grade)).Text(c.Detail);
                    c.Experience = s.ExperienceDays;
                    c.Carried = d.Carried(s.ExperienceDays);
                    c.Engagements = 0;
                    c.Campaigns = m != null && m.InCadre ? m.Campaigns : 1;
                    c.Designated = _rearDesignated.Contains(s.Serial);
                    c.Selected = false;
                    c.Trade = s.Trade;
                    c.Wounded = s.Injured(Math.Max(0, Now));
                    c.Soldier = null;
                    c.Staff = s;
                    into.Add(c);
                }
            }

            into.Sort(MeritOrder);
            int capacity = CapacityOf(kind), taken = 0;
            bool rear = kind == CadreKind.Rear;
            if (rear) Array.Clear(_perTrade, 0, _perTrade.Length);
            for (int i = 0; i < into.Count && taken < capacity; i++)
            {
                CadreCandidate c = into[i];
                if (rear)
                {
                    int t = (int)c.Trade;
                    if (t >= 0 && t < _perTrade.Length)
                    {
                        if (_perTrade[t] >= d.PerTrade) continue;
                        _perTrade[t]++;
                    }
                }

                c.Selected = true;
                taken++;
            }
        }

        /// <summary>
        /// Candidato de la reserva para el hombre <paramref name="serial"/>, que pasa al puesto <paramref name="next"/>. Lo busca
        /// desde ese puesto, porque la relación se recorre en el mismo orden que la vez anterior: sin cambios lo encuentra en
        /// su sitio. Si no lo tenía, toma el último de la reserva, que es el libre si sobra alguno; el que estaba en el puesto
        /// queda al final, donde su hombre todavía lo encuentra.
        /// </summary>
        private static CadreCandidate Take(List<CadreCandidate> pool, ref int next, int serial)
        {
            if (pool == null) return new CadreCandidate();
            int at = next++;
            for (int q = at; q < pool.Count; q++)
            {
                if (pool[q].Serial != serial) continue;
                Swap(pool, at, q);
                return pool[at];
            }

            if (at == pool.Count) pool.Add(new CadreCandidate());
            else Swap(pool, at, pool.Count - 1);
            return pool[at];
        }

        private static void Swap(List<CadreCandidate> pool, int a, int b)
        {
            if (a == b) return;
            CadreCandidate x = pool[a];
            pool[a] = pool[b];
            pool[b] = x;
        }

        private static int Merit(CadreCandidate a, CadreCandidate b)
        {
            if (a.Designated != b.Designated) return a.Designated ? -1 : 1;
            int c = b.Experience.CompareTo(a.Experience);
            if (c != 0) return c;
            c = b.Engagements.CompareTo(a.Engagements);
            return c != 0 ? c : a.Serial.CompareTo(b.Serial);
        }

        /// <summary>
        /// Hombres de la propuesta que pasarían ahora con el repliegue. Los cuenta sin componer la propuesta (0.0.94): la
        /// propuesta toma, por orden de mérito, a cada uno que alcanza el mínimo mientras queden plazas y, en la retaguardia,
        /// mientras su oficio no tenga ya sus plazas. Cuántos toma no depende del orden: en el frente, los que alcanzan el
        /// mínimo hasta llenar las plazas; en la retaguardia, lo que cabe de cada oficio hasta llenarlas.
        /// </summary>
        public int SelectedCount(CadreKind kind)
        {
            CadreDefinition d = DefinitionOf(kind);
            if (d == null) return 0;
            int capacity = CapacityOf(kind), n = 0;
            if (kind == CadreKind.Front)
            {
                IReadOnlyList<Soldier> list = Garrison.Soldiers;
                for (int i = 0; i < list.Count && n < capacity; i++) if (!(list[i].Experience < d.Minimum - 1e-9)) n++;
                return n;
            }

            Array.Clear(_perTrade, 0, _perTrade.Length);
            IReadOnlyList<RearStaffMember> staff = RearStaff.Staff;
            for (int i = 0; i < staff.Count && n < capacity; i++)
            {
                RearStaffMember s = staff[i];
                if (s.ExperienceDays < d.Minimum - 1e-9) continue;
                int t = (int)s.Trade;
                if (t < _perTrade.Length)
                {
                    if (_perTrade[t] >= d.PerTrade) continue;
                    _perTrade[t]++;
                }

                n++;
            }

            return n;
        }

        /// <summary>El mismo texto que <see cref="PostOf"/>, compuesto en <paramref name="into"/> (0.0.94).</summary>
        public TextComposer AddPostOf(TextComposer into, Soldier s)
        {
            if (s == null) return into;
            CrewSlotDefinition post = s.Post;
            if (post != null && s.Squad != null) return into.Add(post.Name).Add(" · ").Add(s.Squad.Callsign);
            switch (s.Status)
            {
                case SoldierStatus.Wounded: return into.Add("HERIDO EN EL PUESTO DE SOCORRO");
                case SoldierStatus.InTransit: return into.Add("EN CAMINO A SU ESCUADRA");
                default: return into.Add("RESERVA DE BASE CENTRAL");
            }
        }

        public string PostOf(Soldier s)
        {
            if (s == null) return string.Empty;
            CrewSlotDefinition post = s.Post;
            if (post != null && s.Squad != null) return post.Name + " · " + s.Squad.Callsign;
            switch (s.Status)
            {
                case SoldierStatus.Wounded: return "HERIDO EN EL PUESTO DE SOCORRO";
                case SoldierStatus.InTransit: return "EN CAMINO A SU ESCUADRA";
                default: return "RESERVA DE BASE CENTRAL";
            }
        }

        public string TradeName(RearTrade trade)
        {
            TradeRoster r = RearStaff != null ? RearStaff.Of(trade) : null;
            return r != null ? r.Definition.Name : trade.ToString().ToUpperInvariant();
        }

        // ---------------------------------------------------------------- Designación

        public CadreResult CanDesignate(CadreKind kind, int serial, out string name, out string detail)
        {
            name = string.Empty;
            CadreDefinition d = DefinitionOf(kind);
            if (d == null)
            {
                detail = "CUADRO NO CONSTITUIDO";
                return CadreResult.NotConfigured;
            }

            double experience;
            RearTrade trade = default(RearTrade);
            if (kind == CadreKind.Front)
            {
                Soldier s = Garrison.BySerial(serial);
                if (s == null)
                {
                    detail = "NO FIGURA EN LA RELACIÓN DE LA GUARNICIÓN";
                    return CadreResult.Unknown;
                }

                name = s.Name;
                experience = s.Experience;
            }
            else
            {
                RearStaffMember m = RearStaff.BySerial(serial);
                if (m == null)
                {
                    detail = "NO FIGURA EN LA PLANTILLA DE RETAGUARDIA";
                    return CadreResult.Unknown;
                }

                name = m.Name;
                experience = m.ExperienceDays;
                trade = m.Trade;
            }

            if (IsDesignated(kind, serial))
            {
                detail = string.Empty;
                return CadreResult.Ok;
            }

            if (experience < d.Minimum - 1e-9)
            {
                detail = "NO ALCANZA EL MÍNIMO DEL CUADRO: " + Number(experience) + " DE " + Number(d.Minimum) + " " + Unit(kind);
                return CadreResult.BelowMinimum;
            }

            List<int> list = kind == CadreKind.Front ? _frontDesignated : _rearDesignated;
            int capacity = CapacityOf(kind);
            if (Alive(kind, list) >= capacity)
            {
                detail = "LAS " + capacity + " PLAZAS DEL CUADRO YA ESTÁN DESIGNADAS";
                return CadreResult.Full;
            }

            if (kind == CadreKind.Rear)
            {
                int inTrade = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    RearStaffMember o = RearStaff.BySerial(list[i]);
                    if (o != null && o.Trade == trade) inTrade++;
                }

                if (inTrade >= d.PerTrade)
                {
                    detail = d.PerTrade == 1 ? "SU OFICIO YA TIENE MAESTRO DESIGNADO" : "SU OFICIO YA TIENE " + d.PerTrade + " MAESTROS DESIGNADOS";
                    return CadreResult.TradeFull;
                }
            }

            detail = string.Empty;
            return CadreResult.Ok;
        }

        /// <summary>
        /// El mismo resultado que <see cref="CanDesignate(CadreKind, int, out string, out string)"/>, con el motivo
        /// compuesto en <paramref name="detail"/> cuando no se puede designar (0.0.94). Si se puede, no escribe nada.
        /// </summary>
        public CadreResult CanDesignate(CadreKind kind, int serial, TextComposer detail)
        {
            CadreDefinition d = DefinitionOf(kind);
            if (d == null)
            {
                detail?.Add("CUADRO NO CONSTITUIDO");
                return CadreResult.NotConfigured;
            }

            double experience;
            RearTrade trade = default(RearTrade);
            if (kind == CadreKind.Front)
            {
                Soldier s = Garrison.BySerial(serial);
                if (s == null)
                {
                    detail?.Add("NO FIGURA EN LA RELACIÓN DE LA GUARNICIÓN");
                    return CadreResult.Unknown;
                }

                experience = s.Experience;
            }
            else
            {
                RearStaffMember m = RearStaff.BySerial(serial);
                if (m == null)
                {
                    detail?.Add("NO FIGURA EN LA PLANTILLA DE RETAGUARDIA");
                    return CadreResult.Unknown;
                }

                experience = m.ExperienceDays;
                trade = m.Trade;
            }

            if (IsDesignated(kind, serial)) return CadreResult.Ok;
            if (experience < d.Minimum - 1e-9)
            {
                if (detail != null) AddNumber(AddNumber(detail.Add("NO ALCANZA EL MÍNIMO DEL CUADRO: "), experience).Add(" DE "), d.Minimum).Add(' ').Add(Unit(kind));
                return CadreResult.BelowMinimum;
            }

            List<int> list = kind == CadreKind.Front ? _frontDesignated : _rearDesignated;
            int capacity = CapacityOf(kind);
            if (Alive(kind, list) >= capacity)
            {
                detail?.Add("LAS ").Add(capacity).Add(" PLAZAS DEL CUADRO YA ESTÁN DESIGNADAS");
                return CadreResult.Full;
            }

            if (kind == CadreKind.Rear)
            {
                int inTrade = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    RearStaffMember o = RearStaff.BySerial(list[i]);
                    if (o != null && o.Trade == trade) inTrade++;
                }

                if (inTrade >= d.PerTrade)
                {
                    if (d.PerTrade == 1) detail?.Add("SU OFICIO YA TIENE MAESTRO DESIGNADO");
                    else detail?.Add("SU OFICIO YA TIENE ").Add(d.PerTrade).Add(" MAESTROS DESIGNADOS");
                    return CadreResult.TradeFull;
                }
            }

            return CadreResult.Ok;
        }

        private int Alive(CadreKind kind, List<int> list)
        {
            int n = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (kind == CadreKind.Front ? Garrison.BySerial(list[i]) != null : RearStaff.BySerial(list[i]) != null) n++;
            }

            return n;
        }

        /// <summary>Alterna la designación. Devuelve true si queda designado.</summary>
        internal bool Toggle(CadreKind kind, int serial)
        {
            List<int> list = kind == CadreKind.Front ? _frontDesignated : _rearDesignated;
            int at = list.IndexOf(serial);
            if (at >= 0)
            {
                list.RemoveAt(at);
                Touch();
                return false;
            }

            int k = 0;
            while (k < list.Count && list[k] < serial) k++;
            list.Insert(k, serial);
            Touch();
            return true;
        }

        internal void Undesignate(CadreKind kind, int serial)
        {
            List<int> list = kind == CadreKind.Front ? _frontDesignated : _rearDesignated;
            if (list.Remove(serial)) Touch();
        }

        // ---------------------------------------------------------------- Suerte de los incorporados

        /// <summary>
        /// Comprueba la suerte de los incorporados: un veterano que falta en la relación cayó, fue evacuado o
        /// causó baja; un maestro que falta en la plantilla causó baja. Devuelve los hombres que salen ahora.
        /// </summary>
        internal void CheckFates(long now, List<CadreMember> fallen)
        {
            fallen.Clear();
            int losses = Garrison != null ? Garrison.TotalKilled + Garrison.TotalEvacuated : 0;
            bool frontChanged = losses != CheckedLosses;
            CheckedLosses = losses;
            for (int i = 0; i < _members.Count; i++)
            {
                CadreMember m = _members[i];
                if (!m.InCadre) continue;
                if (m.Kind == CadreKind.Front)
                {
                    if (!frontChanged || Garrison.BySerial(m.Serial) != null) continue;
                    CasualtyRecord r = LastRecord(m.Serial);
                    if (r != null && r.Kind == CasualtyKind.Killed)
                    {
                        m.Fate = CadreFate.Fallen;
                        m.FatePlace = r.Sector.Length > 0 ? r.Sector + (r.Place.Length > 0 ? " · " + r.Place : string.Empty) : r.Place;
                        m.FateAt = r.Time / 60;
                    }
                    else if (r != null && r.Kind == CasualtyKind.Evacuated)
                    {
                        m.Fate = CadreFate.Evacuated;
                        m.FatePlace = r.Sector;
                        m.FateAt = r.Time / 60;
                    }
                    else
                    {
                        m.Fate = CadreFate.Discharged;
                        m.FatePlace = string.Empty;
                        m.FateAt = now;
                    }
                }
                else
                {
                    if (RearStaff == null || RearStaff.BySerial(m.Serial) != null) continue;
                    m.Fate = CadreFate.Discharged;
                    m.FatePlace = TradeName(m.Trade);
                    m.FateAt = now;
                }

                Undesignate(m.Kind, m.Serial);
                CampaignLosses++;
                if (m.Fate == CadreFate.Fallen)
                {
                    TotalFallen++;
                    _memorial.Insert(0, new CadreFallen
                    {
                        Name = m.Name,
                        Post = m.Post,
                        Campaign = Campaign,
                        Campaigns = m.Campaigns,
                        Minute = m.FateAt,
                        Place = m.FatePlace,
                    });
                    while (_memorial.Count > MaxMemorial) _memorial.RemoveAt(_memorial.Count - 1);
                }

                fallen.Add(m);
                Touch();
            }

            // Designados que salen de la relación sin ser del cuadro.
            if (frontChanged) Prune(CadreKind.Front);
            if (RearStaff != null) Prune(CadreKind.Rear);
        }

        private void Prune(CadreKind kind)
        {
            List<int> list = kind == CadreKind.Front ? _frontDesignated : _rearDesignated;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                bool present = kind == CadreKind.Front ? Garrison.BySerial(list[i]) != null : RearStaff.BySerial(list[i]) != null;
                if (!present)
                {
                    list.RemoveAt(i);
                    Touch();
                }
            }
        }

        private CasualtyRecord LastRecord(int serial)
        {
            IReadOnlyList<CasualtyRecord> register = Garrison.Register;
            for (int i = register.Count - 1; i >= 0; i--) if (register[i].Serial == serial) return register[i];
            return null;
        }

        internal void Note(long minute, string text)
        {
            _journal.Insert(0, new CadreEntry { Minute = minute, Text = text });
            while (_journal.Count > MaxJournal) _journal.RemoveAt(_journal.Count - 1);
            Touch();
        }

        // ---------------------------------------------------------------- Legado del repliegue

        public string LegacyKey => "cmb.cadre";

        /// <summary>La propuesta en curso pasa con el repliegue: nombre, empleo, experiencia conservada y hoja de servicio.</summary>
        public JsonObject CaptureLegacy()
        {
            if (!Configured) return null;
            var front = new JsonArray();
            var rear = new JsonArray();
            var list = new List<CadreCandidate>();
            if (Front != null)
            {
                Proposal(CadreKind.Front, list);
                for (int i = 0; i < list.Count; i++)
                {
                    CadreCandidate c = list[i];
                    if (!c.Selected) continue;
                    Soldier s = c.Soldier;
                    CadreMember m = MemberOf(CadreKind.Front, s.Serial);
                    front.Add(new JsonObject().Set("g", s.Given).Set("a", s.Surname).Set("b", s.Surname2).Set("rk", s.Rank != null ? s.Rank.Id : string.Empty)
                        .Set("x", c.Carried).Set("e", s.Engagements).Set("c", m != null && m.InCadre ? m.Campaigns : 1)
                        .Set("f", m != null && m.InCadre ? m.FirstCampaign : Campaign));
                }
            }

            if (Rear != null)
            {
                Proposal(CadreKind.Rear, list);
                for (int i = 0; i < list.Count; i++)
                {
                    CadreCandidate c = list[i];
                    if (!c.Selected) continue;
                    RearStaffMember s = c.Staff;
                    CadreMember m = MemberOf(CadreKind.Rear, s.Serial);
                    rear.Add(new JsonObject().Set("g", s.Given).Set("a", s.Surname).Set("t", (int)s.Trade).Set("x", c.Carried)
                        .Set("c", m != null && m.InCadre ? m.Campaigns : 1).Set("f", m != null && m.InCadre ? m.FirstCampaign : Campaign));
                }
            }

            var memorial = new JsonArray();
            for (int i = 0; i < _memorial.Count; i++)
            {
                CadreFallen f = _memorial[i];
                memorial.Add(new JsonObject().Set("w", f.Name).Set("p", f.Post).Set("cp", f.Campaign).Set("c", f.Campaigns).Set("m", f.Minute).Set("l", f.Place));
            }

            return new JsonObject().Set("campaign", Campaign).Set("front", front).Set("rear", rear).Set("memorial", memorial)
                .Set("carried", TotalCarried + front.Count + rear.Count).Set("fallen", TotalFallen);
        }

        /// <summary>
        /// Recibe el cuadro de la campaña anterior antes del primer ciclo: cada veterano releva en el sitio a un
        /// hombre de la dotación inicial y cada maestro a un titular de su oficio.
        /// </summary>
        public void ApplyLegacy(JsonObject legacy)
        {
            if (!Configured || legacy == null) return;
            Campaign = Math.Max(1, legacy.GetInt("campaign", 0) + 1);
            TotalCarried = Math.Max(0, legacy.GetInt("carried", 0));
            TotalFallen = Math.Max(0, legacy.GetInt("fallen", 0));
            _memorial.Clear();
            JsonArray memorial = legacy.GetArray("memorial", true);
            for (int i = 0; memorial != null && i < memorial.Count && _memorial.Count < MaxMemorial; i++)
            {
                JsonObject o = memorial[i].AsObject();
                _memorial.Add(new CadreFallen
                {
                    Name = o.GetString("w", string.Empty),
                    Post = o.GetString("p", string.Empty),
                    Campaign = Math.Max(1, o.GetInt("cp", 1)),
                    Campaigns = Math.Max(1, o.GetInt("c", 1)),
                    Minute = Math.Max(0, o.GetLong("m", 0)),
                    Place = o.GetString("l", string.Empty),
                });
            }

            if (Front != null) InductFront(legacy.GetArray("front", true));
            if (Rear != null) InductRear(legacy.GetArray("rear", true));
            Touch();
        }

        private void InductFront(JsonArray list)
        {
            if (list == null || list.Count == 0) return;
            var entries = new List<JsonObject>();
            for (int i = 0; i < list.Count && entries.Count < MaxEntries; i++)
            {
                JsonObject o = list[i].AsObject();
                if (o != null && o.GetString("a", string.Empty).Length > 0) entries.Add(o);
            }

            // El de más experiencia elige plaza primero; a igualdad, el orden de la propuesta.
            var order = new List<int>();
            for (int i = 0; i < entries.Count; i++) order.Add(i);
            order.Sort((x, y) =>
            {
                int c = entries[y].GetDouble("x", 0).CompareTo(entries[x].GetDouble("x", 0));
                return c != 0 ? c : x.CompareTo(y);
            });
            var taken = new HashSet<int>();
            for (int k = 0; k < order.Count; k++)
            {
                JsonObject o = entries[order[k]];
                double x = Math.Max(0, Math.Min(Front.Cap, o.GetDouble("x", 0)));
                Soldier displaced = Weakest(x, taken);
                if (displaced == null) break;
                taken.Add(displaced.Serial);
                CrewSlotDefinition slot = displaced.Post;
                RankDefinition cap = slot != null ? slot.Rank : null;
                RankDefinition rank = Garrison.RankFor(cap, x);
                RankDefinition carried;
                if (Catalog.Ranks.TryGet(o.GetString("rk", string.Empty), out carried) && carried != null
                    && (cap == null || carried.Grade <= cap.Grade) && (rank == null || carried.Grade > rank.Grade)) rank = carried;
                string relieved = displaced.Name;
                string post = PostOf(displaced);
                Soldier s = Garrison.Relieve(displaced, o.GetString("g", string.Empty), o.GetString("a", string.Empty), o.GetString("b", string.Empty), rank, x,
                    Math.Max(0, o.GetInt("e", 0)));
                if (s == null) continue;
                _members.Add(new CadreMember
                {
                    Kind = CadreKind.Front,
                    Serial = s.Serial,
                    Given = s.Given,
                    Surname = s.Surname,
                    Surname2 = s.Surname2,
                    Name = s.Name,
                    Post = post,
                    Relieved = relieved,
                    Campaigns = Math.Max(1, o.GetInt("c", 1)) + 1,
                    FirstCampaign = Math.Max(1, Math.Min(Campaign - 1, o.GetInt("f", Campaign - 1))),
                    Experience = x,
                });
                InductedFront++;
            }

            _members.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Serial.CompareTo(b.Serial));
        }

        /// <summary>
        /// Hombre de la dotación inicial al que releva un veterano: el de menos experiencia (y menor filiación) de
        /// las plazas de jefe; si ninguno tiene menos que el veterano, de las de tirador y tirador selecto; después
        /// del resto de plazas; después de la reserva; por último cualquiera.
        /// </summary>
        private Soldier Weakest(double experience, HashSet<int> taken)
        {
            for (int tier = 0; tier < 4; tier++)
            {
                Soldier best = null;
                IReadOnlyList<Soldier> list = Garrison.Soldiers;
                for (int i = 0; i < list.Count; i++)
                {
                    Soldier s = list[i];
                    if (taken.Contains(s.Serial) || Tier(s) != tier) continue;
                    if (tier < 3 && s.Experience >= experience - 1e-9) continue;
                    if (best == null || s.Experience < best.Experience - 1e-9) best = s;
                }

                if (best != null) return best;
            }

            Soldier any = null;
            IReadOnlyList<Soldier> all = Garrison.Soldiers;
            for (int i = 0; i < all.Count; i++)
            {
                Soldier s = all[i];
                if (taken.Contains(s.Serial)) continue;
                if (any == null || s.Experience < any.Experience - 1e-9) any = s;
            }

            return any;
        }

        private static int Tier(Soldier s)
        {
            CrewSlotDefinition post = s.Post;
            if (post == null) return 3;
            switch (post.Role)
            {
                case CrewRole.Leader: return 0;
                case CrewRole.Gunner:
                case CrewRole.Marksman: return 1;
                default: return 2;
            }
        }

        private void InductRear(JsonArray list)
        {
            if (list == null || list.Count == 0) return;
            var entries = new List<JsonObject>();
            for (int i = 0; i < list.Count && entries.Count < MaxEntries; i++)
            {
                JsonObject o = list[i].AsObject();
                if (o != null && o.GetString("a", string.Empty).Length > 0) entries.Add(o);
            }

            var order = new List<int>();
            for (int i = 0; i < entries.Count; i++) order.Add(i);
            order.Sort((x, y) =>
            {
                int c = entries[y].GetDouble("x", 0).CompareTo(entries[x].GetDouble("x", 0));
                return c != 0 ? c : x.CompareTo(y);
            });
            var taken = new HashSet<int>();
            for (int k = 0; k < order.Count; k++)
            {
                JsonObject o = entries[order[k]];
                int t = o.GetInt("t", -1);
                if (t < 0 || RearStaff.Of((RearTrade)t) == null) continue;
                var trade = (RearTrade)t;
                double days = Math.Max(0, Math.Min(Rear.Cap, o.GetDouble("x", 0)));
                RearStaffMember displaced = null;
                IReadOnlyList<RearStaffMember> staff = RearStaff.Staff;
                for (int i = 0; i < staff.Count; i++)
                {
                    RearStaffMember m = staff[i];
                    if (m.Trade != trade || taken.Contains(m.Serial)) continue;
                    if (displaced == null || m.Experience < displaced.Experience - 1e-9) displaced = m;
                }

                if (displaced == null) continue;
                taken.Add(displaced.Serial);
                string relieved = displaced.Name;
                RearStaffMember s = RearStaff.Relieve(displaced, o.GetString("g", string.Empty), o.GetString("a", string.Empty), days * 1440.0);
                if (s == null) continue;
                _members.Add(new CadreMember
                {
                    Kind = CadreKind.Rear,
                    Serial = s.Serial,
                    Given = s.Given,
                    Surname = s.Surname,
                    Name = s.Name,
                    Post = TradeName(trade),
                    Relieved = relieved,
                    Campaigns = Math.Max(1, o.GetInt("c", 1)) + 1,
                    FirstCampaign = Math.Max(1, Math.Min(Campaign - 1, o.GetInt("f", Campaign - 1))),
                    Experience = days,
                    Trade = trade,
                });
                InductedRear++;
            }

            _members.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Serial.CompareTo(b.Serial));
        }

        // ---------------------------------------------------------------- Guardado

        public string SaveKey => "cmb.cadre";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            if (!Configured) return root;
            root.Set("campaign", Campaign).Set("announced", Announced).Set("now", Now).Set("full", FullReported).Set("losses", CheckedLosses)
                .Set("front", InductedFront).Set("rear", InductedRear).Set("carried", TotalCarried).Set("fallen", TotalFallen).Set("lost", CampaignLosses);
            var members = new JsonArray();
            for (int i = 0; i < _members.Count; i++)
            {
                CadreMember m = _members[i];
                members.Add(new JsonObject().Set("k", (int)m.Kind).Set("n", m.Serial).Set("g", m.Given).Set("a", m.Surname).Set("b", m.Surname2).Set("w", m.Name)
                    .Set("p", m.Post).Set("rv", m.Relieved).Set("c", m.Campaigns).Set("f", m.FirstCampaign).Set("x", m.Experience).Set("t", (int)m.Trade)
                    .Set("s", (int)m.Fate).Set("at", m.FateAt).Set("l", m.FatePlace));
            }

            root.Set("members", members);
            root.Set("df", Ints(_frontDesignated));
            root.Set("dr", Ints(_rearDesignated));
            var memorial = new JsonArray();
            for (int i = 0; i < _memorial.Count; i++)
            {
                CadreFallen f = _memorial[i];
                memorial.Add(new JsonObject().Set("w", f.Name).Set("p", f.Post).Set("cp", f.Campaign).Set("c", f.Campaigns).Set("m", f.Minute).Set("l", f.Place));
            }

            root.Set("memorial", memorial);
            var journal = new JsonArray();
            for (int i = 0; i < _journal.Count; i++) journal.Add(new JsonObject().Set("m", _journal[i].Minute).Set("x", _journal[i].Text));
            root.Set("log", journal);
            return root;
        }

        private static JsonArray Ints(List<int> list)
        {
            var a = new JsonArray();
            for (int i = 0; i < list.Count; i++) a.Add(list[i]);
            return a;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            _members.Clear();
            _frontDesignated.Clear();
            _rearDesignated.Clear();
            _memorial.Clear();
            _journal.Clear();
            Campaign = Math.Max(1, state.GetInt("campaign", 1));
            Announced = state.GetBool("announced", false);
            Now = state.GetLong("now", -1);
            FullReported = state.GetBool("full", false);
            CheckedLosses = state.GetInt("losses", -1);
            InductedFront = Math.Max(0, state.GetInt("front", 0));
            InductedRear = Math.Max(0, state.GetInt("rear", 0));
            TotalCarried = Math.Max(0, state.GetInt("carried", 0));
            TotalFallen = Math.Max(0, state.GetInt("fallen", 0));
            CampaignLosses = Math.Max(0, state.GetInt("lost", 0));
            JsonArray members = state.GetArray("members", true);
            for (int i = 0; members != null && i < members.Count; i++)
            {
                JsonObject o = members[i].AsObject();
                int k = o.GetInt("k", 0), f = o.GetInt("s", 0), t = o.GetInt("t", 0);
                if (k < 0 || k > (int)CadreKind.Rear) continue;
                _members.Add(new CadreMember
                {
                    Kind = (CadreKind)k,
                    Serial = o.GetInt("n", 0),
                    Given = o.GetString("g", string.Empty),
                    Surname = o.GetString("a", string.Empty),
                    Surname2 = o.GetString("b", string.Empty),
                    Name = o.GetString("w", string.Empty),
                    Post = o.GetString("p", string.Empty),
                    Relieved = o.GetString("rv", string.Empty),
                    Campaigns = Math.Max(1, o.GetInt("c", 1)),
                    FirstCampaign = Math.Max(1, o.GetInt("f", 1)),
                    Experience = Math.Max(0, o.GetDouble("x", 0)),
                    Trade = (RearTrade)Math.Max(0, t),
                    Fate = f >= 0 && f <= (int)CadreFate.Discharged ? (CadreFate)f : CadreFate.Serving,
                    FateAt = o.GetLong("at", -1),
                    FatePlace = o.GetString("l", string.Empty),
                });
            }

            ReadInts(state.GetArray("df", true), _frontDesignated);
            ReadInts(state.GetArray("dr", true), _rearDesignated);
            JsonArray memorial = state.GetArray("memorial", true);
            for (int i = 0; memorial != null && i < memorial.Count && _memorial.Count < MaxMemorial; i++)
            {
                JsonObject o = memorial[i].AsObject();
                _memorial.Add(new CadreFallen
                {
                    Name = o.GetString("w", string.Empty),
                    Post = o.GetString("p", string.Empty),
                    Campaign = Math.Max(1, o.GetInt("cp", 1)),
                    Campaigns = Math.Max(1, o.GetInt("c", 1)),
                    Minute = Math.Max(0, o.GetLong("m", 0)),
                    Place = o.GetString("l", string.Empty),
                });
            }

            JsonArray journal = state.GetArray("log", true);
            for (int i = 0; journal != null && i < journal.Count && i < MaxJournal; i++)
            {
                JsonObject o = journal[i].AsObject();
                _journal.Add(new CadreEntry { Minute = o.GetLong("m", 0), Text = o.GetString("x", string.Empty) });
            }

            Touch();
        }

        private static void ReadInts(JsonArray a, List<int> into)
        {
            for (int i = 0; a != null && i < a.Count; i++)
            {
                int v = a[i].AsInt();
                if (v > 0 && !into.Contains(v)) into.Add(v);
            }

            into.Sort();
        }

        public void WriteStateHash(StateHasher hasher)
        {
            if (!Configured) return;
            hasher.Add(Campaign).Add(Announced).Add(Now).Add(FullReported).Add(CheckedLosses).Add(InductedFront).Add(InductedRear).Add(TotalCarried)
                .Add(TotalFallen).Add(CampaignLosses).Add(_members.Count).Add(_frontDesignated.Count).Add(_rearDesignated.Count).Add(_memorial.Count);
            for (int i = 0; i < _members.Count; i++)
            {
                CadreMember m = _members[i];
                hasher.Add((int)m.Kind).Add(m.Serial).Add(m.Campaigns).Add((int)m.Fate).Add(m.FateAt);
            }

            for (int i = 0; i < _frontDesignated.Count; i++) hasher.Add(_frontDesignated[i]);
            for (int i = 0; i < _rearDesignated.Count; i++) hasher.Add(_rearDesignated[i]);
        }

        // ---------------------------------------------------------------- Texto

        public static string Number(double v) => Math.Round(v, 1).ToString("0.#", CultureInfo.InvariantCulture);

        public static string ServiceText(int campaigns) => campaigns <= 1 ? "PRIMERA CAMPAÑA" : campaigns + " CAMPAÑAS";

        /// <summary>El mismo texto que <see cref="Number"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.94).</summary>
        public static TextComposer AddNumber(TextComposer into, double v) => into.Add(Math.Round(v, 1), "0.#");

        /// <summary>El mismo texto que <see cref="ServiceText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.94).</summary>
        public static TextComposer AddServiceText(TextComposer into, int campaigns) => campaigns <= 1 ? into.Add("PRIMERA CAMPAÑA") : into.Add(campaigns).Add(" CAMPAÑAS");

        /// <summary>Nombres de los incorporados de una clase con su plaza, separados por "; ".</summary>
        public string InductedText(CadreKind kind)
        {
            var sb = new StringBuilder(160);
            for (int i = 0; i < _members.Count; i++)
            {
                CadreMember m = _members[i];
                if (m.Kind != kind) continue;
                if (sb.Length > 0) sb.Append("; ");
                sb.Append(m.Name).Append(", ").Append(m.Post).Append(" (").Append(Number(m.Experience)).Append(kind == CadreKind.Front ? " DE EXPERIENCIA, " : " DÍAS, ")
                    .Append(ServiceText(m.Campaigns)).Append(')');
            }

            return sb.ToString();
        }
    }
}
