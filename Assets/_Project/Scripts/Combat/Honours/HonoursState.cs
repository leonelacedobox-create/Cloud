using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Combat.Cadre;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Morale;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Stats;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Personnel;

namespace Retaguardia.Combat.Honours
{
    /// <summary>Suerte del titular de una condecoración.</summary>
    public enum HonourFate : byte
    {
        /// <summary>Sirve en la guarnición o en la retaguardia.</summary>
        Serving = 0,

        /// <summary>Muerto en combate.</summary>
        Fallen = 1,

        /// <summary>Evacuado con heridas graves.</summary>
        Evacuated = 2,

        /// <summary>Baja en su oficio o fuera de la relación por otra causa.</summary>
        Discharged = 3,
    }

    /// <summary>Resultado de una orden sobre una propuesta de recompensa.</summary>
    public enum HonourResult
    {
        Ok = 0,
        NotConfigured = 1,
        Unknown = 2,
        QuotaSpent = 3,
    }

    /// <summary>Orden del mando sobre una propuesta de recompensa.</summary>
    public enum HonourAction
    {
        /// <summary>Conceder en el acto, sin esperar a la junta.</summary>
        Award = 0,

        /// <summary>Reservar o levantar la reserva: la junta no concede una propuesta reservada.</summary>
        Hold = 1,

        /// <summary>Desestimar: no se vuelve a proponer en la campaña.</summary>
        Dismiss = 2,
    }

    /// <summary>Propuesta de recompensa pendiente de la junta.</summary>
    public sealed class HonourProposal
    {
        public int Id { get; internal set; }

        public HonourDefinition Medal { get; internal set; }

        public int Serial { get; internal set; }

        public string Name { get; internal set; } = string.Empty;

        /// <summary>Plaza y escuadra, u oficio y grado.</summary>
        public string Detail { get; internal set; } = string.Empty;

        public string Citation { get; internal set; } = string.Empty;

        /// <summary>Combates, días o infectados de la horda: ordena las propuestas de una misma condecoración.</summary>
        public double Merit { get; internal set; }

        public long Raised { get; internal set; }

        public bool Held { get; internal set; }
    }

    /// <summary>Condecoración concedida a un hombre que figura en esta campaña.</summary>
    public sealed class Decoration
    {
        public HonourDefinition Medal { get; internal set; }

        public int Serial { get; internal set; }

        public string Given { get; internal set; } = string.Empty;

        public string Surname { get; internal set; } = string.Empty;

        public string Surname2 { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        public string Detail { get; internal set; } = string.Empty;

        public string Citation { get; internal set; } = string.Empty;

        /// <summary>Campaña de la concesión.</summary>
        public int Campaign { get; internal set; }

        /// <summary>Minuto de la concesión (de su campaña).</summary>
        public long Minute { get; internal set; }

        public bool Posthumous { get; internal set; }

        /// <summary>Pasó con el cuadro de veteranos desde una campaña anterior.</summary>
        public bool Inherited { get; internal set; }

        public HonourFate Fate { get; internal set; }

        public long FateAt { get; internal set; } = -1;

        public bool Serving => Fate == HonourFate.Serving;
    }

    /// <summary>Asiento del libro de honor, que pasa de campaña en campaña.</summary>
    public sealed class HonourRollEntry
    {
        public string Name { get; internal set; } = string.Empty;

        public string MedalId { get; internal set; } = string.Empty;

        public string Abbr { get; internal set; } = string.Empty;

        public int Campaign { get; internal set; }

        public long Minute { get; internal set; }

        public string Citation { get; internal set; } = string.Empty;

        public bool Posthumous { get; internal set; }
    }

    /// <summary>Estado de un hito del mando.</summary>
    public sealed class MilestoneProgress
    {
        internal MilestoneProgress(HonourDefinition d)
        {
            Definition = d;
            TierCampaigns = new int[d.Tiers.Count];
            TierMinutes = new long[d.Tiers.Count];
        }

        public HonourDefinition Definition { get; }

        /// <summary>Grados de servicio alcanzados.</summary>
        public int Tier { get; internal set; }

        /// <summary>Campaña en que se alcanzó cada grado.</summary>
        public int[] TierCampaigns { get; }

        /// <summary>Minuto de su campaña en que se alcanzó cada grado.</summary>
        public long[] TierMinutes { get; }

        /// <summary>Hito de servicio: cifra de las campañas anteriores.</summary>
        public double Past { get; internal set; }

        /// <summary>Hito de campaña: campañas en que se ganó.</summary>
        public int Earned { get; internal set; }

        /// <summary>Hito de campaña: ganado en la campaña en curso.</summary>
        public bool EarnedNow { get; internal set; }

        public long EarnedAt { get; internal set; } = -1;

        public bool Maxed => Definition.Scope == MilestoneScope.Service ? Tier >= Definition.Tiers.Count : EarnedNow;

        /// <summary>Siguiente grado (o el único de campaña); null si no queda.</summary>
        public HonourTier Next => Definition.Scope == MilestoneScope.Service
            ? (Tier < Definition.Tiers.Count ? Definition.Tiers[Tier] : null)
            : Definition.Tiers.Count > 0 ? Definition.Tiers[0] : null;
    }

    /// <summary>Asiento del diario de la Junta de Recompensas.</summary>
    public sealed class HonourEntry
    {
        public long Minute { get; internal set; }

        public string Text { get; internal set; } = string.Empty;
    }

    /// <summary>Lo que se reconoce en un minuto: grados alcanzados y menciones de campaña.</summary>
    public struct MilestoneReached
    {
        public MilestoneProgress Progress;

        /// <summary>Grado alcanzado (1 en adelante); en los de campaña, 1.</summary>
        public int Tier;

        public double Reward;

        public double Value;
    }

    /// <summary>
    /// Junta de Recompensas (0.0.64, Combate, guardado y legado <c>cmb.honours</c>): condecoraciones individuales e
    /// hitos del mando.
    /// <list type="bullet">
    /// <item>Propuestas: cada hora en punto se propone a quien alcanza el umbral de combates (frente) o de días en su
    /// oficio (retaguardia); al rechazar una horda, al jefe de cada escuadra en posición en el sector. La junta de las
    /// 1900 concede las pendientes por precedencia y mérito mientras quede cupo en la campaña, salvo las reservadas; el
    /// mando puede conceder en el acto, reservar o desestimar. El herido que vuelve al servicio recibe su medalla por
    /// derecho, sin propuesta ni cupo. Quien muere antes de la concesión la recibe a título póstumo.</item>
    /// <item>Efecto: cada condecorado que sirve da moral a su escuadra (tope de la junta) o a la retaguardia, por
    /// <see cref="IMoraleHonours"/>; se calcula del estado, sin cachés que guardar.</item>
    /// <item>Hitos: cifras de servicio (suma de las campañas) con grados que ingresan expedientes de doctrina en el
    /// archivo y efectos por grado (fuente <c>hon:&lt;id&gt;</c>), y menciones de campaña con una condición que no debe
    /// pasarse, que se ganan de nuevo en cada campaña.</item>
    /// <item>Legado: grados y menciones, cifras de servicio, libro de honor, totales y las condecoraciones de los
    /// hombres que pasan con el cuadro de veteranos, que las conservan al relevar.</item>
    /// </list>
    /// </summary>
    public sealed class HonoursState : IStateHashContributor, ISaveParticipant, ILegacyParticipant, IMoraleHonours, IRegroupDividend
    {
        public const string Callsign = "JUNTA DE RECOMPENSAS";

        public const string SourcePrefix = "hon:";

        public const string HordesCounter = "cmb.hordes.repelled";

        public const int MaxProposals = 40;

        public const int MaxDecorations = 96;

        public const int MaxJournal = 12;

        private readonly ModifierRegistry _modifiers;
        private readonly CampaignCounters _counters;
        private readonly ItemId _item;
        private readonly List<HonourDefinition> _medals = new List<HonourDefinition>();
        private readonly List<HonourProposal> _proposals = new List<HonourProposal>();
        private readonly List<long> _dismissed = new List<long>();
        private readonly List<Decoration> _decorations = new List<Decoration>();
        private readonly List<HonourRollEntry> _roll = new List<HonourRollEntry>();
        private readonly List<MilestoneProgress> _milestones = new List<MilestoneProgress>();
        private readonly List<HonourEntry> _journal = new List<HonourEntry>();
        private readonly int[] _awarded;
        private readonly int[] _totals;
        private readonly Dictionary<Squad, double> _squadHonour = new Dictionary<Squad, double>();
        private readonly List<HonourProposal> _order = new List<HonourProposal>();
        private int _cacheGarrison = -1;
        private long _cacheRear = -1;
        private int _cacheRevision = -1;
        private double _rearHonour;

        public HonoursState(GameCatalog catalog, GarrisonState garrison, ThreatState threat, PerimeterState perimeter, MoraleState morale,
            RearPersonnelState rear = null, CadreState cadre = null, EconomyState economy = null, ModifierRegistry modifiers = null, CampaignCounters counters = null)
        {
            Catalog = catalog;
            Garrison = garrison;
            Threat = threat;
            Perimeter = perimeter;
            Rear = rear != null && rear.Configured ? rear : null;
            Cadre = cadre;
            Economy = economy;
            _modifiers = modifiers;
            _counters = counters;
            Board = catalog.HonoursBoard;
            Configured = catalog.HasHonours && garrison != null;
            HasArchive = Configured && economy != null && economy.Catalog.TryGet(Board.Item, out _item);
            if (Configured)
            {
                for (int i = 0; i < catalog.Medals.Count; i++) _medals.Add(catalog.Medals[i]);
                for (int i = 0; i < catalog.Milestones.Count; i++) _milestones.Add(new MilestoneProgress(catalog.Milestones[i]));
                if (morale != null) morale.Honours = this;
            }

            _awarded = new int[_medals.Count];
            _totals = new int[_medals.Count];
        }

        public GameCatalog Catalog { get; }

        public GarrisonState Garrison { get; }

        public ThreatState Threat { get; }

        public PerimeterState Perimeter { get; }

        public RearPersonnelState Rear { get; }

        public CadreState Cadre { get; }

        public EconomyState Economy { get; }

        public HonourDefinition Board { get; }

        public bool Configured { get; }

        /// <summary>Los hitos pueden ingresar expedientes en el archivo.</summary>
        public bool HasArchive { get; }

        public IReadOnlyList<HonourDefinition> Medals => _medals;

        public IReadOnlyList<HonourProposal> Proposals => _proposals;

        /// <summary>Condecoraciones de los hombres de esta campaña, por orden de concesión (las heredadas primero).</summary>
        public IReadOnlyList<Decoration> Decorations => _decorations;

        /// <summary>Libro de honor, de la más reciente a la más antigua, de todas las campañas.</summary>
        public IReadOnlyList<HonourRollEntry> Roll => _roll;

        public IReadOnlyList<MilestoneProgress> Milestones => _milestones;

        public IReadOnlyList<HonourEntry> Journal => _journal;

        public int Campaign { get; internal set; } = 1;

        public long Now { get; internal set; } = -1;

        /// <summary>Parte de apertura dado (o no procedía).</summary>
        public bool Announced { get; internal set; }

        public int SeenHordes { get; internal set; } = -1;

        public int SeenLosses { get; internal set; } = -1;

        /// <summary>Día de la última junta (-1 si no se ha reunido).</summary>
        public long LastJunta { get; internal set; } = -1;

        public int NextId { get; internal set; } = 1;

        public int Inherited { get; internal set; }

        /// <summary>Concedidas en la campaña (sin las heredadas).</summary>
        public int CampaignAwarded { get; internal set; }

        public int TotalAwarded { get; internal set; }

        public int TotalPosthumous { get; internal set; }

        public int FallenDecorated { get; internal set; }

        public double CampaignReward { get; internal set; }

        public double TotalReward { get; internal set; }

        public int CampaignMentions { get; internal set; }

        public int Revision { get; private set; }

        /// <summary>
        /// El Alto Mando abre el libro de hitos del mando con el primer repliegue estratégico: en la primera campaña se
        /// lleva la cuenta del servicio, y los grados alcanzados se inscriben, ingresan y entran en vigor al abrir la segunda.
        /// </summary>
        public bool BookOpen => Campaign > 1;

        internal void Touch() => Revision++;

        // ---------------------------------------------------------------- Consultas

        public int IndexOf(HonourDefinition medal) => _medals.IndexOf(medal);

        public HonourDefinition MedalOf(HonourDeed deed)
        {
            for (int i = 0; i < _medals.Count; i++) if (_medals[i].Deed == deed) return _medals[i];
            return null;
        }

        public HonourDefinition FindMedal(string id)
        {
            for (int i = 0; i < _medals.Count; i++) if (string.Equals(_medals[i].Id, id, StringComparison.Ordinal)) return _medals[i];
            return null;
        }

        /// <summary>Concesiones de la campaña de una condecoración (sin las heredadas).</summary>
        public int AwardedOf(HonourDefinition medal)
        {
            int i = IndexOf(medal);
            return i >= 0 ? _awarded[i] : 0;
        }

        /// <summary>Concesiones en todas las campañas.</summary>
        public int TotalOf(HonourDefinition medal)
        {
            int i = IndexOf(medal);
            return i >= 0 ? _totals[i] : 0;
        }

        /// <summary>Cupo que queda en la campaña (sin límite en las que se conceden por derecho).</summary>
        public int QuotaLeft(HonourDefinition medal)
        {
            if (medal == null) return 0;
            if (medal.Automatic) return int.MaxValue;
            return Math.Max(0, medal.Quota - AwardedOf(medal));
        }

        public HonourProposal FindProposal(int id)
        {
            for (int i = 0; i < _proposals.Count; i++) if (_proposals[i].Id == id) return _proposals[i];
            return null;
        }

        public bool Holds(HonourDefinition medal, int serial)
        {
            for (int i = 0; i < _decorations.Count; i++)
            {
                Decoration d = _decorations[i];
                if (d.Medal == medal && d.Serial == serial) return true;
            }

            return false;
        }

        public bool Proposed(HonourDefinition medal, int serial)
        {
            for (int i = 0; i < _proposals.Count; i++) if (_proposals[i].Medal == medal && _proposals[i].Serial == serial) return true;
            return false;
        }

        public bool Dismissed(HonourDefinition medal, int serial) => _dismissed.BinarySearch(Key(medal, serial)) >= 0;

        private long Key(HonourDefinition medal, int serial) => (long)Math.Max(0, IndexOf(medal)) * 10000000L + serial;

        /// <summary>Condecoraciones de un hombre (frente o retaguardia) en esta campaña.</summary>
        public void DecorationsOf(HonourSide side, int serial, List<Decoration> into)
        {
            into.Clear();
            for (int i = 0; i < _decorations.Count; i++)
            {
                Decoration d = _decorations[i];
                if (d.Serial == serial && d.Medal.Side == side) into.Add(d);
            }
        }

        public int Serving(HonourSide side)
        {
            int n = 0;
            for (int i = 0; i < _decorations.Count; i++) if (_decorations[i].Serving && _decorations[i].Medal.Side == side) n++;
            return n;
        }

        public int PendingOf(HonourDefinition medal)
        {
            int n = 0;
            for (int i = 0; i < _proposals.Count; i++) if (_proposals[i].Medal == medal) n++;
            return n;
        }

        public int HeldCount()
        {
            int n = 0;
            for (int i = 0; i < _proposals.Count; i++) if (_proposals[i].Held) n++;
            return n;
        }

        /// <summary>Minuto de campaña de la próxima junta.</summary>
        public long NextJunta(long now)
        {
            if (Board == null) return -1;
            long day = Math.Max(0, now) / 1440;
            long at = day * 1440 + Board.Minute;
            return at > now && LastJunta != day ? at : at + 1440;
        }

        /// <summary>Cifra de un hito: suma de servicio o de la campaña en curso.</summary>
        public double ValueOf(MilestoneProgress m)
        {
            double now = _counters != null ? _counters.Get(m.Definition.Counter) : 0;
            return m.Definition.Scope == MilestoneScope.Service ? m.Past + now : now;
        }

        public double GuardOf(MilestoneProgress m) => _counters != null && m.Definition.Guard.Length > 0 ? _counters.Get(m.Definition.Guard) : 0;

        /// <summary>Hito de campaña aún al alcance: la condición no se ha pasado.</summary>
        public bool GuardHolds(MilestoneProgress m) => m.Definition.Guard.Length == 0 || GuardOf(m) <= m.Definition.GuardMax + 1e-9;

        public string DividendLabel => "HITOS DEL MANDO";

        /// <summary>
        /// Expedientes que ingresarían al abrir la campaña siguiente (0.0.88): los grados de servicio que el total acumulado
        /// ya alcanza y aún no se han inscrito. En la primera campaña el libro está cerrado y todos los grados esperan al
        /// repliegue; después se inscriben en el minuto en que se alcanzan y el pendiente queda en cero.
        /// </summary>
        public double RegroupDividend(string itemId)
        {
            if (!HasArchive || Economy.Catalog[_item].Id != itemId) return 0;
            double total = 0;
            for (int i = 0; i < _milestones.Count; i++)
            {
                MilestoneProgress m = _milestones[i];
                HonourDefinition d = m.Definition;
                if (d.Scope != MilestoneScope.Service) continue;
                double value = ValueOf(m);
                for (int t = m.Tier; t < d.Tiers.Count && value >= d.Tiers[t].At - 1e-9; t++) total += Math.Max(0, d.Tiers[t].Reward);
            }

            return total;
        }

        public int TiersReached()
        {
            int n = 0;
            for (int i = 0; i < _milestones.Count; i++) if (_milestones[i].Definition.Scope == MilestoneScope.Service) n += _milestones[i].Tier;
            return n;
        }

        public int TiersTotal()
        {
            int n = 0;
            for (int i = 0; i < _milestones.Count; i++) if (_milestones[i].Definition.Scope == MilestoneScope.Service) n += _milestones[i].Definition.Tiers.Count;
            return n;
        }

        public int MentionsTotal()
        {
            int n = 0;
            for (int i = 0; i < _milestones.Count; i++) if (_milestones[i].Definition.Scope == MilestoneScope.Campaign) n += _milestones[i].Earned;
            return n;
        }

        public MilestoneProgress FindMilestone(string id)
        {
            for (int i = 0; i < _milestones.Count; i++) if (string.Equals(_milestones[i].Definition.Id, id, StringComparison.Ordinal)) return _milestones[i];
            return null;
        }

        public static string Source(HonourDefinition milestone) => SourcePrefix + milestone.Id;

        // ---------------------------------------------------------------- Moral

        /// <summary>Moral que dan a una escuadra sus condecorados que sirven en ella, hasta el tope de la junta.</summary>
        public double SquadHonour(Squad q)
        {
            if (!Configured || q == null) return 0;
            Refresh();
            double v;
            return _squadHonour.TryGetValue(q, out v) ? v : 0;
        }

        /// <summary>Moral que dan a la retaguardia sus condecorados presentes, hasta el tope de la junta.</summary>
        public double RearHonour()
        {
            if (!Configured) return 0;
            Refresh();
            return _rearHonour;
        }

        /// <summary>Suma de la moral que dan los condecorados a todas las escuadras.</summary>
        public double FrontHonour()
        {
            if (!Configured) return 0;
            Refresh();
            double t = 0;
            foreach (KeyValuePair<Squad, double> kv in _squadHonour) t += kv.Value;
            return t;
        }

        private void Refresh()
        {
            long rear = Rear != null ? Rear.Revision : 0;
            if (_cacheGarrison == Garrison.Revision && _cacheRear == rear && _cacheRevision == Revision) return;
            _cacheGarrison = Garrison.Revision;
            _cacheRear = rear;
            _cacheRevision = Revision;
            _squadHonour.Clear();
            double rearSum = 0;
            for (int i = 0; i < _decorations.Count; i++)
            {
                Decoration d = _decorations[i];
                if (!d.Serving || d.Medal.Morale <= 0) continue;
                if (d.Medal.Side == HonourSide.Front)
                {
                    Soldier s = Garrison.BySerial(d.Serial);
                    if (s == null || s.Squad == null) continue;
                    double v;
                    _squadHonour.TryGetValue(s.Squad, out v);
                    _squadHonour[s.Squad] = Math.Min(Board.SquadCap, v + d.Medal.Morale);
                }
                else if (Rear != null && Rear.BySerial(d.Serial) != null)
                {
                    rearSum += d.Medal.Morale;
                }
            }

            _rearHonour = Math.Min(Board.RearCap, rearSum);
        }

        // ---------------------------------------------------------------- Órdenes

        public HonourResult CanAct(int id, HonourAction action, out HonourProposal proposal, out string detail)
        {
            proposal = null;
            detail = string.Empty;
            if (!Configured)
            {
                detail = "JUNTA DE RECOMPENSAS NO CONSTITUIDA";
                return HonourResult.NotConfigured;
            }

            proposal = FindProposal(id);
            if (proposal == null)
            {
                detail = "LA PROPUESTA NO FIGURA EN LA RELACIÓN";
                return HonourResult.Unknown;
            }

            if (action == HonourAction.Award && QuotaLeft(proposal.Medal) <= 0)
            {
                detail = "SIN CUPO DE " + proposal.Medal.Abbr + " EN LA CAMPAÑA: " + AwardedOf(proposal.Medal) + " DE " + proposal.Medal.Quota + " CONCEDIDAS";
                return HonourResult.QuotaSpent;
            }

            return HonourResult.Ok;
        }

        internal void Dismiss(HonourProposal p)
        {
            _proposals.Remove(p);
            long key = Key(p.Medal, p.Serial);
            int at = _dismissed.BinarySearch(key);
            if (at < 0) _dismissed.Insert(~at, key);
            Touch();
        }

        internal void ToggleHold(HonourProposal p)
        {
            p.Held = !p.Held;
            Touch();
        }

        // ---------------------------------------------------------------- Propuestas

        internal HonourProposal Propose(HonourDefinition medal, int serial, string name, string detail, string citation, double merit, long now)
        {
            if (!CanPropose(medal, serial)) return null;
            var p = new HonourProposal { Id = NextId++, Medal = medal, Serial = serial, Name = name, Detail = detail, Citation = citation, Merit = merit, Raised = now };
            _proposals.Add(p);
            Touch();
            return p;
        }

        /// <summary>
        /// Si una propuesta de <paramref name="medal"/> para <paramref name="serial"/> entraría en la relación:
        /// medalla a propuesta con cupo de relación, y el hombre sin ella, sin propuesta y sin desestimar.
        /// La revisión horaria la consulta antes de componer el texto (0.0.92): los ya propuestos no asignan memoria.
        /// </summary>
        private bool CanPropose(HonourDefinition medal, int serial)
            => medal != null && !medal.Automatic && _proposals.Count < MaxProposals
               && !Holds(medal, serial) && !Proposed(medal, serial) && !Dismissed(medal, serial);

        /// <summary>Cada hora en punto: combates en línea y días en el oficio desde el umbral.</summary>
        internal void ScanDeeds(long now, List<HonourProposal> raised)
        {
            HonourDefinition combat = MedalOf(HonourDeed.Engagements);
            if (combat != null)
            {
                IReadOnlyList<Soldier> list = Garrison.Soldiers;
                for (int i = 0; i < list.Count; i++)
                {
                    Soldier s = list[i];
                    if (s.Engagements < combat.Threshold || !CanPropose(combat, s.Serial)) continue;
                    HonourProposal p = Propose(combat, s.Serial, s.Name, PostOf(s), s.Engagements + " COMBATES EN LÍNEA", s.Engagements, now);
                    if (p != null) raised.Add(p);
                }
            }

            HonourDefinition service = MedalOf(HonourDeed.Service);
            if (service != null && Rear != null)
            {
                IReadOnlyList<RearStaffMember> staff = Rear.Staff;
                for (int i = 0; i < staff.Count; i++)
                {
                    RearStaffMember m = staff[i];
                    double days = m.ExperienceDays;
                    if (days < service.Threshold || !CanPropose(service, m.Serial)) continue;
                    string trade = TradeName(m.Trade);
                    HonourProposal p = Propose(service, m.Serial, m.Name, trade, Math.Floor(days).ToString("0", CultureInfo.InvariantCulture) + " DÍAS EN SU OFICIO DE " + trade, days, now);
                    if (p != null) raised.Add(p);
                }
            }
        }

        /// <summary>Hordas recién rechazadas: cuenta el contador y propone al jefe de cada escuadra en posición del sector.</summary>
        internal int CheckHordes(long now, List<HonourProposal> raised)
        {
            if (Threat == null) return 0;
            int total = Threat.TotalHordes;
            if (SeenHordes < 0) SeenHordes = total;
            int fresh = total - SeenHordes, repelled = 0;
            SeenHordes = total;
            if (fresh <= 0) return 0;
            HonourDefinition cross = MedalOf(HonourDeed.Horde);
            for (int k = Math.Min(fresh, Threat.Hordes.Count) - 1; k >= 0; k--)
            {
                HordeRecord h = Threat.Hordes[k];
                FrontSector sector = SectorOf(h.Sector);
                if (sector == null || sector.Fallen) continue;
                repelled++;
                if (_counters != null) _counters.Add(HordesCounter, 1);
                if (cross == null) continue;
                IReadOnlyList<Squad> squads = sector.Squads;
                for (int i = 0; i < squads.Count; i++)
                {
                    Squad q = squads[i];
                    if (q.Status != SquadStatus.Posted) continue;
                    Soldier c = q.Commander;
                    if (c == null || c.Status != SoldierStatus.Fit) continue;
                    HonourProposal p = Propose(cross, c.Serial, c.Name, PostOf(c), "HORDA DE " + h.Total + " INFECTADOS RECHAZADA EN " + h.Sector + " EL " + h.When + " AL MANDO DE " + q.Callsign, h.Total, now);
                    if (p != null) raised.Add(p);
                }
            }

            Touch();
            return repelled;
        }

        /// <summary>Cada hora en punto: el herido que ya volvió al servicio recibe su medalla por derecho.</summary>
        internal void CheckReturned(long now, List<Decoration> granted)
        {
            HonourDefinition medal = MedalOf(HonourDeed.Wounded);
            if (medal == null) return;
            IReadOnlyList<CasualtyRecord> register = Garrison.Register;
            for (int i = 0; i < register.Count; i++)
            {
                CasualtyRecord r = register[i];
                if (r.Kind != CasualtyKind.Wounded || !r.Returned || Holds(medal, r.Serial)) continue;
                Soldier s = Garrison.BySerial(r.Serial);
                if (s == null) continue;
                granted.Add(Grant(medal, s.Serial, s, null, PostOf(s), "HERIDO EN COMBATE EN " + r.Place + " EL " + When(r.Time / 60) + ", VUELVE AL SERVICIO", now));
            }
        }

        // ---------------------------------------------------------------- Concesión

        /// <summary>Concede una propuesta: a título póstumo si su titular murió, con su suerte si causó baja.</summary>
        internal Decoration Award(HonourProposal p, long now)
        {
            _proposals.Remove(p);
            Soldier s = p.Medal.Side == HonourSide.Front ? Garrison.BySerial(p.Serial) : null;
            RearStaffMember m = p.Medal.Side == HonourSide.Rear && Rear != null ? Rear.BySerial(p.Serial) : null;
            return Grant(p.Medal, p.Serial, s, m, p.Detail, p.Citation, now, p.Name);
        }

        private Decoration Grant(HonourDefinition medal, int serial, Soldier s, RearStaffMember m, string detail, string citation, long now, string name = null)
        {
            var d = new Decoration
            {
                Medal = medal,
                Serial = serial,
                Name = s != null ? s.Name : m != null ? m.Name : name ?? string.Empty,
                Given = s != null ? s.Given : m != null ? m.Given : string.Empty,
                Surname = s != null ? s.Surname : m != null ? m.Surname : string.Empty,
                Surname2 = s != null ? s.Surname2 : string.Empty,
                Detail = detail,
                Citation = citation,
                Campaign = Campaign,
                Minute = now,
            };

            if (medal.Side == HonourSide.Front && s == null)
            {
                d.Fate = FateFromRegister(serial);
                d.FateAt = now;
                d.Posthumous = d.Fate == HonourFate.Fallen;
            }
            else if (medal.Side == HonourSide.Rear && m == null)
            {
                d.Fate = HonourFate.Discharged;
                d.FateAt = now;
            }

            _decorations.Add(d);
            if (_decorations.Count > MaxDecorations) DropOldest();
            int i = IndexOf(medal);
            if (i >= 0)
            {
                _awarded[i]++;
                _totals[i]++;
            }

            CampaignAwarded++;
            TotalAwarded++;
            if (d.Posthumous) TotalPosthumous++;
            _roll.Insert(0, new HonourRollEntry
            {
                Name = d.Name, MedalId = medal.Id, Abbr = medal.Abbr, Campaign = Campaign, Minute = now, Citation = citation, Posthumous = d.Posthumous,
            });
            int cap = Math.Max(1, Board.Roll);
            while (_roll.Count > cap) _roll.RemoveAt(_roll.Count - 1);
            Touch();
            return d;
        }

        private void DropOldest()
        {
            for (int i = 0; i < _decorations.Count; i++)
            {
                if (_decorations[i].Serving) continue;
                _decorations.RemoveAt(i);
                return;
            }

            _decorations.RemoveAt(0);
        }

        /// <summary>Junta de las 1900: concede por precedencia y mérito mientras quede cupo, salvo las reservadas.</summary>
        internal bool Junta(long now, List<Decoration> granted)
        {
            long day = now / 1440;
            if (Board == null || now % 1440 != Board.Minute || LastJunta == day) return false;
            LastJunta = day;
            List<HonourProposal> order = _order;
            InOrder(order);
            for (int i = 0; i < order.Count; i++)
            {
                HonourProposal p = order[i];
                if (p.Held || QuotaLeft(p.Medal) <= 0) continue;
                granted.Add(Award(p, now));
            }

            Touch();
            return true;
        }

        private static int Precedence(HonourProposal a, HonourProposal b)
        {
            if (a.Medal.Order != b.Medal.Order) return a.Medal.Order.CompareTo(b.Medal.Order);
            if (Math.Abs(a.Merit - b.Merit) > 1e-9) return b.Merit.CompareTo(a.Merit);
            if (a.Raised != b.Raised) return a.Raised.CompareTo(b.Raised);
            return a.Id.CompareTo(b.Id);
        }

        /// <summary>La misma comparación, creada una vez (0.0.92): <c>Sort(Precedence)</c> creaba un delegado en cada llamada.</summary>
        private static readonly Comparison<HonourProposal> PrecedenceOrder = Precedence;

        /// <summary>Propuestas en el orden en que las resolvería la junta.</summary>
        public void InOrder(List<HonourProposal> into)
        {
            into.Clear();
            into.AddRange(_proposals);
            into.Sort(PrecedenceOrder);
        }

        // ---------------------------------------------------------------- Suerte

        /// <summary>Con cada baja nueva en la guarnición o la retaguardia: suerte de los condecorados que ya no figuran.</summary>
        internal void CheckFates(long now, List<Decoration> lost)
        {
            lost.Clear();
            int losses = Garrison.TotalKilled + Garrison.TotalEvacuated;
            bool front = losses != SeenLosses;
            SeenLosses = losses;
            for (int i = 0; i < _decorations.Count; i++)
            {
                Decoration d = _decorations[i];
                if (!d.Serving) continue;
                if (d.Medal.Side == HonourSide.Front)
                {
                    if (!front || Garrison.BySerial(d.Serial) != null) continue;
                    d.Fate = FateFromRegister(d.Serial);
                }
                else
                {
                    if (Rear == null || Rear.BySerial(d.Serial) != null) continue;
                    d.Fate = HonourFate.Discharged;
                }

                d.FateAt = now;
                if (d.Fate == HonourFate.Fallen) FallenDecorated++;
                lost.Add(d);
            }

            if (lost.Count > 0) Touch();
        }

        private HonourFate FateFromRegister(int serial)
        {
            IReadOnlyList<CasualtyRecord> register = Garrison.Register;
            for (int i = register.Count - 1; i >= 0; i--)
            {
                CasualtyRecord r = register[i];
                if (r.Serial != serial || r.Kind == CasualtyKind.Wounded) continue;
                return r.Kind == CasualtyKind.Killed ? HonourFate.Fallen : HonourFate.Evacuated;
            }

            return HonourFate.Discharged;
        }

        /// <summary>Lugar de la última baja de un hombre en la relación.</summary>
        public string PlaceOf(int serial)
        {
            IReadOnlyList<CasualtyRecord> register = Garrison.Register;
            for (int i = register.Count - 1; i >= 0; i--) if (register[i].Serial == serial && register[i].Kind != CasualtyKind.Wounded) return register[i].Place;
            return string.Empty;
        }

        // ---------------------------------------------------------------- Hitos

        /// <summary>Grados de servicio y menciones de campaña alcanzados en este minuto, con su ingreso en el archivo.</summary>
        internal void CheckMilestones(long now, List<MilestoneReached> reached)
        {
            reached.Clear();
            if (!BookOpen) return;
            for (int i = 0; i < _milestones.Count; i++)
            {
                MilestoneProgress m = _milestones[i];
                HonourDefinition d = m.Definition;
                double value = ValueOf(m);
                if (d.Scope == MilestoneScope.Service)
                {
                    bool up = false;
                    while (m.Tier < d.Tiers.Count && value >= d.Tiers[m.Tier].At - 1e-9)
                    {
                        HonourTier t = d.Tiers[m.Tier];
                        m.TierCampaigns[m.Tier] = Campaign;
                        m.TierMinutes[m.Tier] = now;
                        m.Tier++;
                        up = true;
                        reached.Add(new MilestoneReached { Progress = m, Tier = m.Tier, Reward = Deposit(t.Reward), Value = value });
                    }

                    if (up) ApplyEffects(m);
                }
                else if (!m.EarnedNow && d.Tiers.Count > 0 && value >= d.Tiers[0].At - 1e-9 && GuardHolds(m))
                {
                    m.EarnedNow = true;
                    m.EarnedAt = now;
                    m.Earned++;
                    CampaignMentions++;
                    reached.Add(new MilestoneReached { Progress = m, Tier = 1, Reward = Deposit(d.Tiers[0].Reward), Value = value });
                }
            }

            if (reached.Count > 0) Touch();
        }

        private double Deposit(double amount)
        {
            if (!HasArchive || amount <= 0) return 0;
            double added = Economy.Base.Add(_item, amount);
            CampaignReward += added;
            TotalReward += added;
            return added;
        }

        private void ApplyEffects(MilestoneProgress m)
        {
            if (_modifiers == null || m.Definition.Effects.Count == 0) return;
            string source = Source(m.Definition);
            if (m.Tier <= 0)
            {
                if (_modifiers.HasSource(source)) _modifiers.SetSource(source, new StatModifier[0]);
                return;
            }

            _modifiers.SetSource(source, Scaled(m.Definition.Effects, m.Tier));
        }

        /// <summary>Efectos de un hito escalados a sus grados: suma y porcentaje por grado, factor elevado al grado.</summary>
        public static StatModifier[] Scaled(IReadOnlyList<StatModifier> effects, int tier)
        {
            var list = new StatModifier[effects.Count];
            for (int i = 0; i < effects.Count; i++)
            {
                StatModifier e = effects[i];
                double v = e.Kind == ModifierKind.Multiply ? Math.Pow(e.Value, tier) : e.Value * tier;
                list[i] = new StatModifier(e.Stat, e.Kind, v);
            }

            return list;
        }

        private void ApplyAllEffects()
        {
            for (int i = 0; i < _milestones.Count; i++) if (_milestones[i].Definition.Scope == MilestoneScope.Service) ApplyEffects(_milestones[i]);
        }

        internal void Note(long minute, string text)
        {
            _journal.Insert(0, new HonourEntry { Minute = minute, Text = text });
            while (_journal.Count > MaxJournal) _journal.RemoveAt(_journal.Count - 1);
            Touch();
        }

        // ---------------------------------------------------------------- Legado

        public string LegacyKey => "cmb.honours";

        public JsonObject CaptureLegacy()
        {
            if (!Configured) return null;
            var root = new JsonObject().Set("campaign", Campaign).Set("awarded", TotalAwarded).Set("posthumous", TotalPosthumous).Set("fallen", FallenDecorated)
                .Set("reward", TotalReward);
            var ms = new JsonArray();
            var past = new JsonObject();
            for (int i = 0; i < _milestones.Count; i++)
            {
                MilestoneProgress m = _milestones[i];
                var tc = new JsonArray();
                for (int k = 0; k < m.Tier; k++) tc.Add(m.TierCampaigns[k]);
                ms.Add(new JsonObject().Set("id", m.Definition.Id).Set("t", m.Tier).Set("tc", tc).Set("e", m.Earned));
                if (m.Definition.Scope == MilestoneScope.Service) past.Set(m.Definition.Counter, ValueOf(m));
            }

            root.Set("milestones", ms).Set("past", past);
            var totals = new JsonObject();
            for (int i = 0; i < _medals.Count; i++) totals.Set(_medals[i].Id, _totals[i]);
            root.Set("totals", totals);
            root.Set("roll", RollArray());
            var holders = new JsonArray();
            if (Cadre != null && Cadre.Configured)
            {
                var list = new List<CadreCandidate>();
                var mine = new List<Decoration>();
                Carry(CadreKind.Front, HonourSide.Front, list, mine, holders);
                Carry(CadreKind.Rear, HonourSide.Rear, list, mine, holders);
            }

            root.Set("holders", holders);
            return root;
        }

        private void Carry(CadreKind kind, HonourSide side, List<CadreCandidate> list, List<Decoration> mine, JsonArray holders)
        {
            Cadre.Proposal(kind, list);
            for (int i = 0; i < list.Count; i++)
            {
                CadreCandidate c = list[i];
                if (!c.Selected) continue;
                DecorationsOf(side, c.Serial, mine);
                var medals = new JsonArray();
                for (int k = 0; k < mine.Count; k++)
                {
                    Decoration d = mine[k];
                    if (!d.Serving) continue;
                    medals.Add(new JsonObject().Set("m", d.Medal.Id).Set("cp", d.Campaign).Set("at", d.Minute).Set("c", d.Citation));
                }

                if (medals.Count == 0) continue;
                string g, a, b;
                if (c.Soldier != null)
                {
                    g = c.Soldier.Given;
                    a = c.Soldier.Surname;
                    b = c.Soldier.Surname2;
                }
                else
                {
                    g = c.Staff.Given;
                    a = c.Staff.Surname;
                    b = string.Empty;
                }

                holders.Add(new JsonObject().Set("k", (int)kind).Set("g", g).Set("a", a).Set("b", b).Set("d", medals));
            }
        }

        public void ApplyLegacy(JsonObject legacy)
        {
            if (!Configured || legacy == null) return;
            Campaign = Math.Max(1, legacy.GetInt("campaign", 0) + 1);
            TotalAwarded = Math.Max(0, legacy.GetInt("awarded", 0));
            TotalPosthumous = Math.Max(0, legacy.GetInt("posthumous", 0));
            FallenDecorated = Math.Max(0, legacy.GetInt("fallen", 0));
            TotalReward = Math.Max(0, legacy.GetDouble("reward", 0));
            JsonObject past = legacy.Has("past") ? legacy.GetObject("past") : null;
            JsonArray ms = legacy.GetArray("milestones", true);
            for (int i = 0; ms != null && i < ms.Count; i++)
            {
                JsonObject o = ms[i].AsObject();
                MilestoneProgress m = FindMilestone(o.GetString("id", string.Empty));
                if (m == null) continue;
                ReadTiers(m, o);
                m.Earned = Math.Max(0, o.GetInt("e", 0));
            }

            for (int i = 0; i < _milestones.Count; i++)
            {
                MilestoneProgress m = _milestones[i];
                if (m.Definition.Scope == MilestoneScope.Service && past != null) m.Past = Math.Max(0, past.GetDouble(m.Definition.Counter, 0));
            }

            JsonObject totals = legacy.Has("totals") ? legacy.GetObject("totals") : null;
            for (int i = 0; totals != null && i < _medals.Count; i++) _totals[i] = Math.Max(0, totals.GetInt(_medals[i].Id, 0));
            ReadRoll(legacy.GetArray("roll", true));
            if (Cadre != null && Cadre.Configured) Reattach(legacy.GetArray("holders", true));
            ApplyAllEffects();
            Touch();
        }

        private static void ReadTiers(MilestoneProgress m, JsonObject o)
        {
            m.Tier = Math.Max(0, Math.Min(m.Definition.Tiers.Count, o.GetInt("t", 0)));
            JsonArray tc = o.GetArray("tc", true);
            for (int k = 0; k < m.Tier; k++) m.TierCampaigns[k] = tc != null && k < tc.Count ? Math.Max(1, tc[k].AsInt()) : 1;
        }

        /// <summary>Devuelve a los hombres del cuadro sus condecoraciones, por su nombre, en el número con que relevaron.</summary>
        private void Reattach(JsonArray holders)
        {
            for (int i = 0; holders != null && i < holders.Count; i++)
            {
                JsonObject o = holders[i].AsObject();
                int k = o.GetInt("k", 0);
                if (k < 0 || k > (int)CadreKind.Rear) continue;
                var kind = (CadreKind)k;
                string g = o.GetString("g", string.Empty), a = o.GetString("a", string.Empty), b = o.GetString("b", string.Empty);
                CadreMember member = null;
                IReadOnlyList<CadreMember> members = Cadre.Members;
                for (int j = 0; j < members.Count; j++)
                {
                    CadreMember c = members[j];
                    if (c.Kind != kind || !c.InCadre || c.Given != g || c.Surname != a || (kind == CadreKind.Front && c.Surname2 != b)) continue;
                    member = c;
                    break;
                }

                if (member == null) continue;
                Soldier s = kind == CadreKind.Front ? Garrison.BySerial(member.Serial) : null;
                RearStaffMember r = kind == CadreKind.Rear && Rear != null ? Rear.BySerial(member.Serial) : null;
                if (s == null && r == null) continue;
                JsonArray medals = o.GetArray("d", true);
                for (int j = 0; medals != null && j < medals.Count; j++)
                {
                    JsonObject m = medals[j].AsObject();
                    HonourDefinition medal = FindMedal(m.GetString("m", string.Empty));
                    if (medal == null || (medal.Side == HonourSide.Front) != (kind == CadreKind.Front) || Holds(medal, member.Serial)) continue;
                    _decorations.Add(new Decoration
                    {
                        Medal = medal,
                        Serial = member.Serial,
                        Given = g,
                        Surname = a,
                        Surname2 = b,
                        Name = s != null ? s.Name : r.Name,
                        Detail = s != null ? PostOf(s) : TradeName(r.Trade),
                        Citation = m.GetString("c", string.Empty),
                        Campaign = Math.Max(1, Math.Min(Campaign - 1, m.GetInt("cp", 1))),
                        Minute = Math.Max(0, m.GetLong("at", 0)),
                        Inherited = true,
                    });
                    Inherited++;
                }
            }
        }

        private JsonArray RollArray()
        {
            var roll = new JsonArray();
            for (int i = 0; i < _roll.Count; i++)
            {
                HonourRollEntry e = _roll[i];
                roll.Add(new JsonObject().Set("w", e.Name).Set("m", e.MedalId).Set("ab", e.Abbr).Set("cp", e.Campaign).Set("at", e.Minute).Set("c", e.Citation).Set("p", e.Posthumous));
            }

            return roll;
        }

        private void ReadRoll(JsonArray roll)
        {
            _roll.Clear();
            int cap = Board != null ? Math.Max(1, Board.Roll) : 1;
            for (int i = 0; roll != null && i < roll.Count && _roll.Count < cap; i++)
            {
                JsonObject o = roll[i].AsObject();
                _roll.Add(new HonourRollEntry
                {
                    Name = o.GetString("w", string.Empty),
                    MedalId = o.GetString("m", string.Empty),
                    Abbr = o.GetString("ab", string.Empty),
                    Campaign = Math.Max(1, o.GetInt("cp", 1)),
                    Minute = Math.Max(0, o.GetLong("at", 0)),
                    Citation = o.GetString("c", string.Empty),
                    Posthumous = o.GetBool("p", false),
                });
            }
        }

        // ---------------------------------------------------------------- Guardado

        public string SaveKey => "cmb.honours";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            if (!Configured) return root;
            root.Set("campaign", Campaign).Set("now", Now).Set("announced", Announced).Set("hordes", SeenHordes).Set("losses", SeenLosses).Set("junta", LastJunta)
                .Set("next", NextId).Set("inherited", Inherited).Set("cawarded", CampaignAwarded).Set("awarded", TotalAwarded).Set("posthumous", TotalPosthumous)
                .Set("fallen", FallenDecorated).Set("creward", CampaignReward).Set("reward", TotalReward).Set("mentions", CampaignMentions);
            var proposals = new JsonArray();
            for (int i = 0; i < _proposals.Count; i++)
            {
                HonourProposal p = _proposals[i];
                proposals.Add(new JsonObject().Set("id", p.Id).Set("m", p.Medal.Id).Set("n", p.Serial).Set("w", p.Name).Set("d", p.Detail).Set("c", p.Citation)
                    .Set("x", p.Merit).Set("at", p.Raised).Set("h", p.Held));
            }

            root.Set("proposals", proposals);
            var dismissed = new JsonArray();
            for (int i = 0; i < _dismissed.Count; i++) dismissed.Add(_dismissed[i]);
            root.Set("dismissed", dismissed);
            var decorations = new JsonArray();
            for (int i = 0; i < _decorations.Count; i++)
            {
                Decoration d = _decorations[i];
                decorations.Add(new JsonObject().Set("m", d.Medal.Id).Set("n", d.Serial).Set("g", d.Given).Set("a", d.Surname).Set("b", d.Surname2).Set("w", d.Name)
                    .Set("d", d.Detail).Set("c", d.Citation).Set("cp", d.Campaign).Set("at", d.Minute).Set("p", d.Posthumous).Set("i", d.Inherited).Set("f", (int)d.Fate)
                    .Set("fa", d.FateAt));
            }

            root.Set("decorations", decorations);
            var counts = new JsonObject();
            var totals = new JsonObject();
            for (int i = 0; i < _medals.Count; i++)
            {
                counts.Set(_medals[i].Id, _awarded[i]);
                totals.Set(_medals[i].Id, _totals[i]);
            }

            root.Set("counts", counts).Set("totals", totals);
            var ms = new JsonArray();
            for (int i = 0; i < _milestones.Count; i++)
            {
                MilestoneProgress m = _milestones[i];
                var tc = new JsonArray();
                var tm = new JsonArray();
                for (int k = 0; k < m.Tier; k++)
                {
                    tc.Add(m.TierCampaigns[k]);
                    tm.Add(m.TierMinutes[k]);
                }

                ms.Add(new JsonObject().Set("id", m.Definition.Id).Set("t", m.Tier).Set("tc", tc).Set("tm", tm).Set("past", m.Past).Set("e", m.Earned)
                    .Set("en", m.EarnedNow).Set("ea", m.EarnedAt));
            }

            root.Set("milestones", ms);
            root.Set("roll", RollArray());
            var journal = new JsonArray();
            for (int i = 0; i < _journal.Count; i++) journal.Add(new JsonObject().Set("m", _journal[i].Minute).Set("x", _journal[i].Text));
            root.Set("log", journal);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            _proposals.Clear();
            _dismissed.Clear();
            _decorations.Clear();
            _journal.Clear();
            Array.Clear(_awarded, 0, _awarded.Length);
            Array.Clear(_totals, 0, _totals.Length);
            for (int i = 0; i < _milestones.Count; i++)
            {
                MilestoneProgress m = _milestones[i];
                m.Tier = 0;
                m.Past = 0;
                m.Earned = 0;
                m.EarnedNow = false;
                m.EarnedAt = -1;
            }

            Campaign = Math.Max(1, state.GetInt("campaign", 1));
            Now = state.GetLong("now", -1);
            Announced = state.GetBool("announced", false);
            SeenHordes = state.GetInt("hordes", -1);
            SeenLosses = state.GetInt("losses", -1);
            LastJunta = state.GetLong("junta", -1);
            NextId = Math.Max(1, state.GetInt("next", 1));
            Inherited = Math.Max(0, state.GetInt("inherited", 0));
            CampaignAwarded = Math.Max(0, state.GetInt("cawarded", 0));
            TotalAwarded = Math.Max(0, state.GetInt("awarded", 0));
            TotalPosthumous = Math.Max(0, state.GetInt("posthumous", 0));
            FallenDecorated = Math.Max(0, state.GetInt("fallen", 0));
            CampaignReward = Math.Max(0, state.GetDouble("creward", 0));
            TotalReward = Math.Max(0, state.GetDouble("reward", 0));
            CampaignMentions = Math.Max(0, state.GetInt("mentions", 0));
            JsonArray proposals = state.GetArray("proposals", true);
            for (int i = 0; proposals != null && i < proposals.Count; i++)
            {
                JsonObject o = proposals[i].AsObject();
                HonourDefinition medal = FindMedal(o.GetString("m", string.Empty));
                if (medal == null || medal.Automatic) continue;
                _proposals.Add(new HonourProposal
                {
                    Id = Math.Max(1, o.GetInt("id", 1)),
                    Medal = medal,
                    Serial = o.GetInt("n", 0),
                    Name = o.GetString("w", string.Empty),
                    Detail = o.GetString("d", string.Empty),
                    Citation = o.GetString("c", string.Empty),
                    Merit = o.GetDouble("x", 0),
                    Raised = o.GetLong("at", 0),
                    Held = o.GetBool("h", false),
                });
            }

            JsonArray dismissed = state.GetArray("dismissed", true);
            for (int i = 0; dismissed != null && i < dismissed.Count; i++)
            {
                long v = dismissed[i].AsLong();
                int at = _dismissed.BinarySearch(v);
                if (at < 0) _dismissed.Insert(~at, v);
            }

            JsonArray decorations = state.GetArray("decorations", true);
            for (int i = 0; decorations != null && i < decorations.Count && _decorations.Count < MaxDecorations; i++)
            {
                JsonObject o = decorations[i].AsObject();
                HonourDefinition medal = FindMedal(o.GetString("m", string.Empty));
                if (medal == null) continue;
                int f = o.GetInt("f", 0);
                _decorations.Add(new Decoration
                {
                    Medal = medal,
                    Serial = o.GetInt("n", 0),
                    Given = o.GetString("g", string.Empty),
                    Surname = o.GetString("a", string.Empty),
                    Surname2 = o.GetString("b", string.Empty),
                    Name = o.GetString("w", string.Empty),
                    Detail = o.GetString("d", string.Empty),
                    Citation = o.GetString("c", string.Empty),
                    Campaign = Math.Max(1, o.GetInt("cp", 1)),
                    Minute = Math.Max(0, o.GetLong("at", 0)),
                    Posthumous = o.GetBool("p", false),
                    Inherited = o.GetBool("i", false),
                    Fate = f >= 0 && f <= (int)HonourFate.Discharged ? (HonourFate)f : HonourFate.Serving,
                    FateAt = o.GetLong("fa", -1),
                });
            }

            JsonObject counts = state.Has("counts") ? state.GetObject("counts") : null;
            JsonObject totals = state.Has("totals") ? state.GetObject("totals") : null;
            for (int i = 0; i < _medals.Count; i++)
            {
                _awarded[i] = counts != null ? Math.Max(0, counts.GetInt(_medals[i].Id, 0)) : 0;
                _totals[i] = totals != null ? Math.Max(0, totals.GetInt(_medals[i].Id, 0)) : 0;
            }

            JsonArray ms = state.GetArray("milestones", true);
            for (int i = 0; ms != null && i < ms.Count; i++)
            {
                JsonObject o = ms[i].AsObject();
                MilestoneProgress m = FindMilestone(o.GetString("id", string.Empty));
                if (m == null) continue;
                ReadTiers(m, o);
                JsonArray tm = o.GetArray("tm", true);
                for (int k = 0; k < m.Tier; k++) m.TierMinutes[k] = tm != null && k < tm.Count ? Math.Max(0, tm[k].AsLong()) : 0;
                m.Past = Math.Max(0, o.GetDouble("past", 0));
                m.Earned = Math.Max(0, o.GetInt("e", 0));
                m.EarnedNow = o.GetBool("en", false);
                m.EarnedAt = o.GetLong("ea", -1);
            }

            ReadRoll(state.GetArray("roll", true));
            JsonArray journal = state.GetArray("log", true);
            for (int i = 0; journal != null && i < journal.Count && i < MaxJournal; i++)
            {
                JsonObject o = journal[i].AsObject();
                _journal.Add(new HonourEntry { Minute = o.GetLong("m", 0), Text = o.GetString("x", string.Empty) });
            }

            ApplyAllEffects();
            Touch();
        }

        public void WriteStateHash(StateHasher hasher)
        {
            if (!Configured) return;
            hasher.Add(Campaign).Add(Now).Add(Announced).Add(SeenHordes).Add(SeenLosses).Add(LastJunta).Add(NextId).Add(Inherited).Add(CampaignAwarded).Add(TotalAwarded)
                .Add(TotalPosthumous).Add(FallenDecorated).Add(CampaignReward).Add(TotalReward).Add(CampaignMentions).Add(_proposals.Count).Add(_dismissed.Count)
                .Add(_decorations.Count).Add(_roll.Count);
            for (int i = 0; i < _proposals.Count; i++) hasher.Add(_proposals[i].Id).Add(_proposals[i].Serial).Add(_proposals[i].Held);
            for (int i = 0; i < _decorations.Count; i++) hasher.Add(IndexOf(_decorations[i].Medal)).Add(_decorations[i].Serial).Add((int)_decorations[i].Fate);
            for (int i = 0; i < _medals.Count; i++) hasher.Add(_awarded[i]).Add(_totals[i]);
            for (int i = 0; i < _milestones.Count; i++) hasher.Add(_milestones[i].Tier).Add(_milestones[i].Past).Add(_milestones[i].Earned).Add(_milestones[i].EarnedNow);
        }

        // ---------------------------------------------------------------- Texto

        public string PostOf(Soldier s) => Cadre != null ? Cadre.PostOf(s) : s.Squad != null ? s.Squad.Callsign : "RESERVA";

        public string TradeName(RearTrade trade) => Cadre != null ? Cadre.TradeName(trade) : trade.ToString().ToUpperInvariant();

        private FrontSector SectorOf(string callsign)
        {
            if (Perimeter == null) return null;
            IReadOnlyList<FrontSector> sectors = Perimeter.Sectors;
            for (int i = 0; i < sectors.Count; i++) if (string.Equals(sectors[i].Callsign, callsign, StringComparison.Ordinal)) return sectors[i];
            return null;
        }

        public static string When(long minute) => RearPersonnelState.When(minute);

        public static string Number(double v) => v.ToString("#,0", CultureInfo.InvariantCulture).Replace(",", ".");

        public static string Roman(int n)
        {
            switch (n)
            {
                case 1: return "I";
                case 2: return "II";
                case 3: return "III";
                case 4: return "IV";
                case 5: return "V";
                default: return n.ToString(CultureInfo.InvariantCulture);
            }
        }

        /// <summary>El mismo texto que <see cref="When"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.92).</summary>
        public static TextComposer AddWhen(TextComposer into, long minute) => RearPersonnelState.AddWhen(into, minute);

        /// <summary>El mismo texto que <see cref="Number"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.92).</summary>
        public static TextComposer AddNumber(TextComposer into, double v)
        {
            int start = into.Length;
            return into.Add(v, "#,0").Replace(start, ',', '.');
        }

        /// <summary>El mismo texto que <see cref="Roman"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.92).</summary>
        public static TextComposer AddRoman(TextComposer into, int n) => n >= 1 && n <= 5 ? into.Add(Roman(n)) : into.Add((double)n, "0");

        public static string FateText(HonourFate f)
        {
            switch (f)
            {
                case HonourFate.Fallen: return "MUERTO EN COMBATE";
                case HonourFate.Evacuated: return "EVACUADO";
                case HonourFate.Discharged: return "BAJA";
                default: return "EN SERVICIO";
            }
        }
    }
}
