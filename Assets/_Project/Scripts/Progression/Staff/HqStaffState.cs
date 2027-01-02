using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Stats;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Personnel;
using Retaguardia.Progression.Contracts;
using Retaguardia.Progression.Doctrine;
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Research;

namespace Retaguardia.Progression.Staff
{
    /// <summary>Situación de una propuesta de la Jefatura de Estado Mayor.</summary>
    public enum HqProposalStatus : byte
    {
        /// <summary>Elevada al mando, pendiente de aprobar o denegar.</summary>
        Open = 0,

        /// <summary>Aprobada por el mando y cursada.</summary>
        Approved = 1,

        /// <summary>Denegada por el mando: no se repite hasta pasadas las horas de la Jefatura.</summary>
        Declined = 2,

        /// <summary>Decaída: dejó de proceder o la competencia pasó a la Jefatura.</summary>
        Lapsed = 3,

        /// <summary>Aprobada, pero la orden no tuvo efecto.</summary>
        Failed = 4,
    }

    /// <summary>Resultado de una orden a la Jefatura de Estado Mayor.</summary>
    public enum HqResult : byte
    {
        Ok = 0,
        NotReady = 1,
        Unknown = 2,
        NotOpen = 3,
        Refused = 4,
        Unchanged = 5,
    }

    /// <summary>Propuesta elevada al mando en una competencia no delegada.</summary>
    public sealed class HqProposal
    {
        internal HqProposal(int number, StaffArea area, string action, string target, string text, string reason, long raisedAt)
        {
            Number = number;
            Area = area;
            Action = action;
            Target = target;
            Key = action + ":" + target;
            Targets = target.Length > 0 ? target.Split(',') : new string[0];
            Text = text;
            Reason = reason;
            RaisedAt = raisedAt;
        }

        public int Number { get; }

        public StaffArea Area { get; }

        /// <summary>Orden que cursa al aprobarse: open, doc, acc, dlv o reg.</summary>
        public string Action { get; }

        /// <summary>Destino de la orden: expediente, medida, contratos separados por comas o vacío.</summary>
        public string Target { get; }

        /// <summary>Clave de la propuesta para no repetir una denegada.</summary>
        public string Key { get; }

        /// <summary>Destinos de la orden por separado.</summary>
        public IReadOnlyList<string> Targets { get; }

        public string Text { get; }

        public string Reason { get; }

        public long RaisedAt { get; }

        public HqProposalStatus Status { get; internal set; }

        public long ResolvedAt { get; internal set; } = -1;

        public string Result { get; internal set; } = string.Empty;

        public bool IsOpen => Status == HqProposalStatus.Open;
    }

    /// <summary>Anotación del diario de la Jefatura.</summary>
    public sealed class HqNote
    {
        internal HqNote(long minute, StaffArea area, bool own, string text)
        {
            Minute = minute;
            Area = area;
            Own = own;
            Text = text;
        }

        public long Minute { get; }

        public StaffArea Area { get; }

        /// <summary>Actuación de la Jefatura por delegación (frente a propuestas y resoluciones del mando).</summary>
        public bool Own { get; }

        public string Text { get; }
    }

    /// <summary>Parte diario de Estado Mayor.</summary>
    public sealed class HqReport
    {
        internal HqReport(int day, long minute, double valuation, double gain, int actions, int open, List<string> lines)
        {
            Day = day;
            Minute = minute;
            Valuation = valuation;
            Gain = gain;
            Actions = actions;
            Open = open;
            Lines = lines;
        }

        public int Day { get; }

        public long Minute { get; }

        /// <summary>Valoración del Alto Mando al dar el parte.</summary>
        public double Valuation { get; }

        /// <summary>Lo ganado en valoración desde el parte anterior.</summary>
        public double Gain { get; }

        /// <summary>Actuaciones por delegación desde el parte anterior.</summary>
        public int Actions { get; }

        public int Open { get; }

        public IReadOnlyList<string> Lines { get; }
    }

    /// <summary>Lo que la revisión propone o hace en una competencia.</summary>
    public struct HqPlan
    {
        public HqPlan(string action, string target, string text, string reason)
        {
            Action = action;
            Target = target;
            Text = text;
            Reason = reason;
        }

        public string Action { get; }

        public string Target { get; }

        public string Text { get; }

        public string Reason { get; }

        public bool Valid => Action != null;

        public string Key => Action + ":" + Target;
    }

    /// <summary>
    /// Jefatura de Estado Mayor de Base Central (0.0.70). Cierra la Fase 5: integra en una sola mesa la Sección
    /// Técnica de Investigación, la Oficina de Doctrina con su cuadro de mando, el enlace del Alto Mando y el repliegue.
    /// <list type="bullet">
    /// <item>Revisa cada hora, en el minuto de la oficina, las cuatro competencias: ESTUDIOS (cola de estudio),
    /// DOCTRINA (recomendación del cuadro), CONTRATOS (pliego y entregas) y REPLIEGUE (asesoría de valoración).</item>
    /// <item>En las delegadas actúa con las mismas órdenes del mando; en las demás eleva una propuesta por competencia,
    /// abierta mientras procede, que el mando aprueba (se cursa en el acto) o deniega (no se repite en sus horas).</item>
    /// <item>Para el pliego estima el ritmo de cada contador desde el pliego anterior (24 h) y acepta lo que se cumple
    /// con margen; un límite solo si el ritmo no lo supera; una entrega si Base Central ya la cubre.</item>
    /// <item>Da el parte de Estado Mayor a su hora con una línea por área y la serie de valoración; la asesoría de
    /// repliegue la emite cuando lo ganado en 24 h baja de la razón de la oficina sobre la media diaria.</item>
    /// </list>
    /// Las delegaciones y el total de actuaciones pasan con el repliegue.
    /// </summary>
    public sealed class HqStaffState : IStateHashContributor, ISaveParticipant, ILegacyParticipant
    {
        public const string Callsign = "JEFATURA DE ESTADO MAYOR";

        public const string ActionsCounter = "prog.staff.actions";

        public const string ApprovedCounter = "prog.staff.approved";

        public const string OpenAction = "open";

        public const string DoctrineAction = "doc";

        public const string AcceptAction = "acc";

        public const string DeliverAction = "dlv";

        public const string RegroupAction = "reg";

        public const int AreaCount = 4;

        public const int MaxProposals = 24;

        public const int MaxJournal = 40;

        public const int MaxReports = 7;

        private readonly CampaignCounters _counters;
        private readonly bool[] _delegated = new bool[AreaCount];
        private readonly int[] _actions = new int[AreaCount];
        private readonly string[] _refusal = { string.Empty, string.Empty, string.Empty, string.Empty };
        private readonly StaffDefinition[] _areas = new StaffDefinition[AreaCount];
        private readonly List<HqProposal> _proposals = new List<HqProposal>();
        private readonly List<HqNote> _journal = new List<HqNote>();
        private readonly List<HqReport> _reports = new List<HqReport>();
        private readonly List<double> _series = new List<double>();
        private readonly Dictionary<string, long> _declined = new Dictionary<string, long>(StringComparer.Ordinal);
        private readonly Dictionary<string, double> _snapshot = new Dictionary<string, double>(StringComparer.Ordinal);
        private readonly List<string> _counterKeys = new List<string>();

        public HqStaffState(GameCatalog catalog, EconomyState economy, CampaignCounters counters, ResearchState research, DoctrineBoardState board,
            ContractState contracts, PrestigeState prestige, RearPersonnelState rear = null)
        {
            Catalog = catalog;
            Economy = economy;
            _counters = counters;
            Research = research;
            Board = board;
            Contracts = contracts;
            Prestige = prestige;
            Rear = rear;
            Configured = catalog != null && catalog.HasStaff && economy != null && counters != null;
            Office = Configured ? catalog.StaffOffice : null;
            if (!Configured) return;
            foreach (StaffDefinition d in catalog.StaffDelegations)
            {
                _areas[(int)d.Area] = d;
                _delegated[(int)d.Area] = d.Default;
            }

            foreach (ContractDefinition d in catalog.ContractList)
            {
                if (d.Goal == ContractGoal.Deliver || d.Counter.Length == 0 || _counterKeys.Contains(d.Counter)) continue;
                _counterKeys.Add(d.Counter);
            }

            _counterKeys.Sort(string.CompareOrdinal);
        }

        public GameCatalog Catalog { get; }

        public EconomyState Economy { get; }

        public ResearchState Research { get; }

        public DoctrineBoardState Board { get; }

        public ContractState Contracts { get; }

        public PrestigeState Prestige { get; }

        public RearPersonnelState Rear { get; }

        public bool Configured { get; }

        public StaffDefinition Office { get; }

        public string SaveKey => "prog.staff";

        public string LegacyKey => "prog.staff";

        public bool Started { get; internal set; }

        public long Now { get; internal set; } = -1;

        /// <summary>Propuestas numeradas en la campaña.</summary>
        public int Serial { get; private set; }

        public int TotalActions { get; private set; }

        public int TotalRaised { get; private set; }

        public int TotalApproved { get; private set; }

        public int TotalDeclined { get; private set; }

        public int TotalLapsed { get; private set; }

        public int TotalFailed { get; private set; }

        /// <summary>Órdenes de la Jefatura que la oficina correspondiente denegó.</summary>
        public int TotalRefusals { get; private set; }

        public int Reviews { get; private set; }

        /// <summary>Actuaciones por delegación desde el último parte.</summary>
        public int ActionsSinceReport { get; private set; }

        /// <summary>Jornada del último pliego atendido (−1 si aún no hubo).</summary>
        public int PliegoSeen { get; internal set; } = -1;

        /// <summary>Minuto de la foto de contadores de la que sale el ritmo de los contratos (−1 sin foto).</summary>
        public long SnapshotAt { get; private set; } = -1;

        /// <summary>Jornada del parte en que la Jefatura solicitó el repliegue por delegación (−1 nunca).</summary>
        public int RegroupAskedDay { get; internal set; } = -1;

        /// <summary>Valoración ganada entre los dos últimos partes (−1 sin serie).</summary>
        public double LastGain { get; private set; } = -1;

        /// <summary>Media diaria de valoración de la campaña al último parte.</summary>
        public double LastAverage { get; private set; }

        /// <summary>Actuaciones de campañas anteriores (legado).</summary>
        public int PastActions { get; private set; }

        /// <summary>Campañas anteriores con la Jefatura en servicio (legado).</summary>
        public int PastCampaigns { get; private set; }

        public bool Inherited { get; private set; }

        public IReadOnlyList<HqProposal> Proposals => _proposals;

        public IReadOnlyList<HqNote> Journal => _journal;

        public IReadOnlyList<HqReport> Reports => _reports;

        /// <summary>Valoración del Alto Mando en cada parte (la más reciente al final).</summary>
        public IReadOnlyList<double> Series => _series;

        public int Revision { get; private set; }

        public void Touch() => Revision++;

        /// <summary>El valor es una competencia del catálogo de áreas (0.0.89: una orden con un área fuera de rango se rechaza).</summary>
        public static bool IsArea(StaffArea a) => (int)a >= 0 && (int)a < AreaCount;

        public bool IsDelegated(StaffArea a) => IsArea(a) && _delegated[(int)a];

        public StaffDefinition DefinitionOf(StaffArea a) => IsArea(a) ? _areas[(int)a] : null;

        public int ActionsOf(StaffArea a) => IsArea(a) ? _actions[(int)a] : 0;

        public int DelegatedCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < AreaCount; i++) if (_delegated[i]) n++;
                return n;
            }
        }

        public int OpenCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _proposals.Count; i++) if (_proposals[i].IsOpen) n++;
                return n;
            }
        }

        public HqProposal OpenProposal(StaffArea a)
        {
            for (int i = 0; i < _proposals.Count; i++)
            {
                if (_proposals[i].IsOpen && _proposals[i].Area == a) return _proposals[i];
            }

            return null;
        }

        public HqProposal FindProposal(int number)
        {
            for (int i = 0; i < _proposals.Count; i++)
            {
                if (_proposals[i].Number == number) return _proposals[i];
            }

            return null;
        }

        /// <summary>Hasta qué minuto no se repite una propuesta denegada (−1 si no lo está).</summary>
        public long DeclinedUntil(string key) => _declined.TryGetValue(key, out long until) ? until : -1;

        public bool IsDeclined(string key, long now) => _declined.TryGetValue(key, out long until) && now < until;

        /// <summary>Abreviaturas de las competencias delegadas: "EST, DOC" o "NINGUNA".</summary>
        public string DelegatedText()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < AreaCount; i++)
            {
                if (!_delegated[i] || _areas[i] == null) continue;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(_areas[i].Abbr);
            }

            return sb.Length > 0 ? sb.ToString() : "NINGUNA";
        }

        /// <summary>El mismo texto que <see cref="DelegatedText"/>, compuesto en <paramref name="into"/> (0.0.95).</summary>
        public TextComposer AddDelegatedText(TextComposer into)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            int start = into.Length;
            for (int i = 0; i < AreaCount; i++)
            {
                if (!_delegated[i] || _areas[i] == null) continue;
                if (into.Length > start) into.Add(", ");
                into.Add(_areas[i].Abbr);
            }

            return into.Length > start ? into : into.Add("NINGUNA");
        }

        // ---------------------------------------------------------------- Planes de cada competencia

        /// <summary>Expediente que abriría la Jefatura: el de menos horas que se puede abrir ahora (null si ninguno).</summary>
        public ResearchFile PickResearch()
        {
            if (Research == null || !Research.Configured || !Research.Started) return null;
            if (Research.Queue.Count >= Research.QueueCapacity) return null;
            ResearchFile best = null;
            for (int i = 0; i < Research.Files.Count; i++)
            {
                ResearchFile f = Research.Files[i];
                // Sin cadenas en la revisión: solo los disponibles pasan a la comprobación completa (material y cola).
                if (Research.StatusOf(f) != ResearchStatus.Available) continue;
                if (best != null && f.Definition.Hours >= best.Definition.Hours - 1e-9) continue;
                if (!Research.Openable(f)) continue;
                if (best == null || f.Definition.Hours < best.Definition.Hours - 1e-9) best = f;
            }

            return best;
        }

        public HqPlan PlanResearch()
        {
            ResearchFile f = PickResearch();
            if (f == null) return default(HqPlan);
            string cost = f.Definition.Cost.IsEmpty ? "SIN MATERIAL" : "MATERIAL " + f.Definition.Cost.Describe(Economy.Catalog);
            return new HqPlan(OpenAction, f.Id, "ABRIR EL EXPEDIENTE " + f.Title,
                "COLA DE ESTUDIO " + Research.Queue.Count + "/" + Research.QueueCapacity + "; " + ResearchState.Number(f.Definition.Hours) + " H DE ESTUDIO, " + cost);
        }

        public HqPlan PlanDoctrine()
        {
            if (Board == null || !Board.Configured || !Board.Open) return default(HqPlan);
            if (Board.RecommendationKind == BoardRecommendationKind.None || Board.RecommendationId.Length == 0) return default(HqPlan);
            return new HqPlan(DoctrineAction, Board.RecommendationId, "ATENDER LA RECOMENDACIÓN DEL CUADRO: " + Board.RecommendationTitle(), Board.RecommendationReason());
        }

        /// <summary>Si hay un pliego que la Jefatura aún no ha estudiado.</summary>
        public bool FreshPliego => Contracts != null && Contracts.Configured && Contracts.Started && Contracts.LastPliegoDay >= 0 && Contracts.LastPliegoDay != PliegoSeen;

        /// <summary>Cifra que el ritmo desde la foto daría en las horas del contrato (−1 sin foto o sin tiempo).</summary>
        public double ExpectedOf(ContractDefinition d)
        {
            if (SnapshotAt < 0 || Now <= SnapshotAt || d.Counter.Length == 0) return -1;
            double base0 = _snapshot.TryGetValue(d.Counter, out double v) ? v : 0;
            double rate = (_counters.Get(d.Counter) - base0) / (Now - SnapshotAt);
            return Math.Max(0, rate) * d.Hours * 60.0;
        }

        /// <summary>Si la Jefatura aceptaría la oferta y por qué.</summary>
        public bool Feasible(ContractOffer o, out string reason)
        {
            ContractDefinition d = o.Definition;
            if (d.Goal == ContractGoal.Deliver)
            {
                double held = Economy.Base.Get(d.Item);
                reason = d.Abbr + ": " + ContractState.Number(held) + " EN BASE CENTRAL DE " + ContractState.Number(o.Amount);
                return held + 1e-9 >= o.Amount;
            }

            double expected = ExpectedOf(d);
            if (expected < 0)
            {
                reason = d.Abbr + ": SIN RITMO MEDIDO";
                return false;
            }

            reason = d.Abbr + ": PREVISTOS " + ContractState.Number(expected) + " DE " + ContractState.Number(o.Amount) + " " + d.Label + " EN " + d.Hours + " H";
            return d.Goal == ContractGoal.Reach ? expected + 1e-9 >= o.Amount * Office.ContractMargin : expected <= o.Amount + 1e-9;
        }

        /// <summary>Ofertas del pliego en curso que la Jefatura aceptaría, en orden y hasta las plazas libres.</summary>
        public HqPlan PlanAccept()
        {
            if (Contracts == null || !Contracts.Configured || !Contracts.Started) return default(HqPlan);
            int free = Contracts.FreeSlots;
            if (free <= 0) return default(HqPlan);
            StringBuilder ids = null, abbrs = null, reasons = null;
            foreach (ContractOffer o in Contracts.Offers)
            {
                if (free <= 0) break;
                if (!Feasible(o, out string reason)) continue;
                free--;
                if (ids == null)
                {
                    ids = new StringBuilder();
                    abbrs = new StringBuilder();
                    reasons = new StringBuilder();
                }
                else
                {
                    ids.Append(',');
                    abbrs.Append(", ");
                    reasons.Append("; ");
                }

                ids.Append(o.Id);
                abbrs.Append(o.Definition.Abbr);
                reasons.Append(reason);
            }

            return ids == null ? default(HqPlan) : new HqPlan(AcceptAction, ids.ToString(), "ACEPTAR " + abbrs, reasons.ToString());
        }

        /// <summary>Contratos de entrega en curso con material en Base Central.</summary>
        public HqPlan PlanDeliver()
        {
            if (Contracts == null || !Contracts.Configured || !Contracts.Started) return default(HqPlan);
            StringBuilder ids = null, abbrs = null, reasons = null;
            foreach (ContractRun r in Contracts.Active)
            {
                if (r.Definition.Goal != ContractGoal.Deliver || r.AcceptedAt == Now) continue;
                if (Economy.Base.Get(r.Definition.Item) < 1e-9) continue;
                if (ids == null)
                {
                    ids = new StringBuilder();
                    abbrs = new StringBuilder();
                    reasons = new StringBuilder();
                }
                else
                {
                    ids.Append(',');
                    abbrs.Append(", ");
                    reasons.Append("; ");
                }

                ids.Append(r.Id);
                abbrs.Append(r.Definition.Abbr);
                reasons.Append(r.Definition.Abbr).Append(": ").Append(ContractState.Number(Economy.Base.Get(r.Definition.Item))).Append(" EN BASE CENTRAL, FALTAN ")
                    .Append(ContractState.Number(Math.Max(0, r.Amount - r.Delivered)));
            }

            return ids == null ? default(HqPlan) : new HqPlan(DeliverAction, ids.ToString(), "ENTREGAR " + abbrs, reasons.ToString());
        }

        /// <summary>Si la asesoría aconseja el repliegue: autorizado, sin solicitar y con la valoración estancada.</summary>
        public bool RegroupAdvised()
        {
            if (Prestige == null || !Prestige.Configured || !Prestige.Authorized || Prestige.Requested) return false;
            if (_series.Count < 2 || LastGain < 0) return false;
            return LastGain < Office.RegroupRatio * LastAverage - 1e-9;
        }

        public bool RegroupAdvised(out string reason)
        {
            bool advised = RegroupAdvised();
            reason = advised ? RegroupReason() : string.Empty;
            return advised;
        }

        /// <summary>Motivo de la asesoría con la valoración del último parte.</summary>
        public string RegroupReason()
        {
            if (Prestige == null || !Prestige.Configured) return string.Empty;
            return "VALORACIÓN " + Fixed(Prestige.Valuation) + ": +" + Fixed(Math.Max(0, LastGain)) + " EN 24 H FRENTE A UNA MEDIA DE " + Fixed(LastAverage)
                   + " POR JORNADA; REPLIEGUE AUTORIZADO CON " + Prestige.Earned + " EXPEDIENTES";
        }

        /// <summary>El mismo texto que <see cref="RegroupReason"/>, compuesto en <paramref name="into"/> (0.0.95).</summary>
        public TextComposer AddRegroupReason(TextComposer into)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            if (Prestige == null || !Prestige.Configured) return into;
            AddFixed(into.Add("VALORACIÓN "), Prestige.Valuation).Add(": +");
            AddFixed(into, Math.Max(0, LastGain)).Add(" EN 24 H FRENTE A UNA MEDIA DE ");
            return AddFixed(into, LastAverage).Add(" POR JORNADA; REPLIEGUE AUTORIZADO CON ").Add(Prestige.Earned).Add(" EXPEDIENTES");
        }

        public HqPlan PlanRegroup()
        {
            return RegroupAdvised() ? new HqPlan(RegroupAction, string.Empty, "SOLICITAR EL REPLIEGUE ESTRATÉGICO", RegroupReason()) : default(HqPlan);
        }

        /// <summary>Si una propuesta abierta sigue procediendo.</summary>
        public bool Pertinent(HqProposal p)
        {
            switch (p.Action)
            {
                case OpenAction:
                {
                    ResearchFile f = Research != null ? Research.Find(p.Target) : null;
                    // Histéresis: una falta pasajera de material no retira la propuesta (se eleva con material; si falta al
                    // aprobarla, la aprobación queda sin efecto). Decae si el expediente deja de estar disponible o la cola se llena.
                    return f != null && Research.StatusOf(f) == ResearchStatus.Available && Research.Queue.Count < Research.QueueCapacity;
                }
                case DoctrineAction:
                    return Board != null && Board.Open && Board.RecommendationKind != BoardRecommendationKind.None && Board.RecommendationId == p.Target;
                case AcceptAction:
                {
                    if (Contracts == null || !Contracts.Started || Contracts.FreeSlots <= 0) return false;
                    for (int i = 0; i < p.Targets.Count; i++) if (Contracts.FindOffer(p.Targets[i]) != null) return true;
                    return false;
                }
                case DeliverAction:
                {
                    if (Contracts == null || !Contracts.Started) return false;
                    for (int i = 0; i < p.Targets.Count; i++)
                    {
                        ContractRun r = Contracts.FindActive(p.Targets[i]);
                        if (r != null && r.Definition.Goal == ContractGoal.Deliver && Economy.Base.Get(r.Definition.Item) > 1e-9) return true;
                    }

                    return false;
                }
                case RegroupAction:
                    return Prestige != null && Prestige.Authorized && !Prestige.Requested;
                default:
                    return false;
            }
        }

        // ---------------------------------------------------------------- Parte de Estado Mayor

        /// <summary>Líneas del parte de Estado Mayor con la situación de ahora.</summary>
        public List<string> ReportLines(double gain)
        {
            var lines = new List<string>(6);
            if (Rear != null && Rear.Configured)
            {
                int present = 0, duty = 0;
                foreach (TradeRoster r in Rear.Rosters)
                {
                    present += r.Present;
                    duty += r.OnDuty;
                }

                lines.Add("PERSONAL DE RETAGUARDIA: " + duty + " EN SERVICIO DE " + present + " PRESENTES.");
            }

            if (Research == null || !Research.Configured || !Research.Started) lines.Add("ESTUDIOS: SECCIÓN TÉCNICA SIN CONSTITUIR.");
            else
            {
                ResearchFile f = Research.Studying;
                string head = f != null ? f.Title + " EN ESTUDIO, CIERRE EN " + ResearchState.Hours(Research.HoursToClose(f)) : "SIN EXPEDIENTE EN ESTUDIO";
                lines.Add("ESTUDIOS: " + head + "; COLA " + Research.Queue.Count + "/" + Research.QueueCapacity + "; " + Research.ClosedCount() + " EXPEDIENTES CERRADOS.");
            }

            if (Board == null || !Board.Configured || !Board.Open) lines.Add("DOCTRINA: OFICINA DE DOCTRINA SIN CONSTITUIR.");
            else
            {
                string rec = Board.RecommendationKind != BoardRecommendationKind.None ? "RECOMIENDA " + Board.RecommendationTitle() : "SIN MEDIDA AL ALCANCE QUE MEJORE LOS INDICADORES";
                lines.Add("DOCTRINA: ÍNDICE DEL CUADRO " + Fixed(Board.Index) + "; " + rec + ".");
            }

            if (Contracts == null || !Contracts.Configured || !Contracts.Started) lines.Add("CONTRATOS: ENLACE DEL ALTO MANDO SIN SERVICIO.");
            else
            {
                lines.Add("CONTRATOS: CRÉDITO " + Contracts.Credit + "/100; " + Contracts.Active.Count + " EN CURSO DE " + Contracts.Slots + " PLAZAS; " + Contracts.TotalFulfilled
                          + " CUMPLIDOS, " + (Contracts.TotalFailed + Contracts.TotalAbandoned) + " INCUMPLIDOS.");
            }

            if (Prestige != null && Prestige.Configured)
            {
                string regroup = Prestige.Requested ? "REPLIEGUE SOLICITADO" : Prestige.Authorized ? "REPLIEGUE AUTORIZADO" : "REPLIEGUE NO AUTORIZADO";
                lines.Add("ALTO MANDO: VALORACIÓN " + Fixed(Prestige.Valuation) + " (+" + Fixed(gain) + " EN 24 H); JORNADA " + Prestige.Days + "; " + regroup + ".");
            }

            int open = OpenCount;
            lines.Add("JEFATURA: DELEGADAS " + DelegatedText() + "; " + ActionsSinceReport + " ACTUACIONES EN 24 H; " + open + (open == 1 ? " PROPUESTA ABIERTA." : " PROPUESTAS ABIERTAS."));
            return lines;
        }

        // ---------------------------------------------------------------- Mutaciones

        internal void SetDelegated(StaffArea a, bool on)
        {
            _delegated[(int)a] = on;
            _refusal[(int)a] = string.Empty;
            Touch();
        }

        internal void Snapshot(long now)
        {
            SnapshotAt = now;
            for (int i = 0; i < _counterKeys.Count; i++) _snapshot[_counterKeys[i]] = _counters.Get(_counterKeys[i]);
        }

        internal HqProposal Raise(StaffArea area, HqPlan plan, long now)
        {
            Serial++;
            TotalRaised++;
            var p = new HqProposal(Serial, area, plan.Action, plan.Target ?? string.Empty, plan.Text, plan.Reason, now);
            _proposals.Add(p);
            Trim();
            Touch();
            return p;
        }

        internal void Resolve(HqProposal p, HqProposalStatus status, long now, string result)
        {
            p.Status = status;
            p.ResolvedAt = now;
            p.Result = result ?? string.Empty;
            switch (status)
            {
                case HqProposalStatus.Approved:
                    TotalApproved++;
                    break;
                case HqProposalStatus.Declined:
                    TotalDeclined++;
                    _declined[p.Key] = now + Office.DeclineHours * 60L;
                    break;
                case HqProposalStatus.Lapsed:
                    TotalLapsed++;
                    break;
                case HqProposalStatus.Failed:
                    TotalFailed++;
                    break;
            }

            Trim();
            Touch();
        }

        internal void CountAction(StaffArea area, int n = 1)
        {
            _actions[(int)area] += n;
            TotalActions += n;
            ActionsSinceReport += n;
            _counters.Add(ActionsCounter, n);
        }

        /// <summary>Anota una orden denegada; devuelve false si es la misma que la anterior de la competencia.</summary>
        internal bool Refused(StaffArea area, string detail)
        {
            TotalRefusals++;
            if (_refusal[(int)area] == detail) return false;
            _refusal[(int)area] = detail;
            return true;
        }

        internal void ClearRefusal(StaffArea area) => _refusal[(int)area] = string.Empty;

        internal void CountReview() => Reviews++;

        internal void Note(long now, StaffArea area, bool own, string text)
        {
            _journal.Insert(0, new HqNote(now, area, own, text));
            if (_journal.Count > MaxJournal) _journal.RemoveAt(_journal.Count - 1);
            Touch();
        }

        internal HqReport AddReport(long now, double gain, List<string> lines)
        {
            double valuation = Prestige != null && Prestige.Configured ? Prestige.Valuation : 0;
            var r = new HqReport((int)(now / 1440), now, valuation, gain, ActionsSinceReport, OpenCount, lines);
            _reports.Insert(0, r);
            if (_reports.Count > MaxReports) _reports.RemoveAt(_reports.Count - 1);
            _series.Add(valuation);
            while (_series.Count > Office.SeriesDays) _series.RemoveAt(0);
            LastGain = gain;
            int days = Prestige != null && Prestige.Configured ? Math.Max(1, Prestige.Days) : 1;
            LastAverage = valuation / days;
            ActionsSinceReport = 0;
            Touch();
            return r;
        }

        /// <summary>Lo ganado en valoración desde el último parte (o desde el inicio, sin parte previo).</summary>
        public double GainSinceReport()
        {
            double v = Prestige != null && Prestige.Configured ? Prestige.Valuation : 0;
            return v - (_series.Count > 0 ? _series[_series.Count - 1] : 0);
        }

        private void Trim()
        {
            // Las abiertas no se descartan nunca; de las resueltas se guardan las más recientes.
            int i = 0;
            while (_proposals.Count > MaxProposals && i < _proposals.Count)
            {
                if (!_proposals[i].IsOpen) _proposals.RemoveAt(i);
                else i++;
            }
        }

        public static string Fixed(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);

        /// <summary>La misma cifra que <see cref="Fixed"/>, compuesta en <paramref name="into"/> (0.0.95).</summary>
        public static TextComposer AddFixed(TextComposer into, double v)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            return into.Add(v, "0.0");
        }

        public static string AreaName(StaffArea a)
        {
            switch (a)
            {
                case StaffArea.Research: return "ESTUDIOS";
                case StaffArea.Doctrine: return "DOCTRINA";
                case StaffArea.Contracts: return "CONTRATOS";
                default: return "REPLIEGUE";
            }
        }

        public static string StatusName(HqProposalStatus s)
        {
            switch (s)
            {
                case HqProposalStatus.Open: return "ABIERTA";
                case HqProposalStatus.Approved: return "APROBADA";
                case HqProposalStatus.Declined: return "DENEGADA";
                case HqProposalStatus.Lapsed: return "DECAÍDA";
                default: return "SIN EFECTO";
            }
        }

        // ---------------------------------------------------------------- Guardado

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            if (!Configured) return root;
            root.Set("started", Started).Set("now", Now).Set("serial", Serial).Set("actions", TotalActions).Set("raised", TotalRaised).Set("approved", TotalApproved)
                .Set("declined", TotalDeclined).Set("lapsed", TotalLapsed).Set("failed", TotalFailed).Set("refusals", TotalRefusals).Set("reviews", Reviews)
                .Set("since", ActionsSinceReport).Set("pliego", PliegoSeen).Set("snapAt", SnapshotAt).Set("regroupDay", RegroupAskedDay).Set("gain", LastGain)
                .Set("avg", LastAverage).Set("pastActions", PastActions).Set("pastCampaigns", PastCampaigns).Set("inherited", Inherited);
            var areas = new JsonArray();
            for (int i = 0; i < AreaCount; i++)
            {
                areas.Add(new JsonObject().Set("on", _delegated[i]).Set("n", _actions[i]).Set("r", _refusal[i]));
            }

            root.Set("areas", areas);
            var proposals = new JsonArray();
            for (int i = 0; i < _proposals.Count; i++)
            {
                HqProposal p = _proposals[i];
                proposals.Add(new JsonObject().Set("n", p.Number).Set("a", (int)p.Area).Set("x", p.Action).Set("t", p.Target).Set("tx", p.Text).Set("rs", p.Reason)
                    .Set("at", p.RaisedAt).Set("s", (int)p.Status).Set("ra", p.ResolvedAt).Set("r", p.Result));
            }

            root.Set("proposals", proposals);
            var declined = new JsonArray();
            var keys = new List<string>(_declined.Keys);
            keys.Sort(string.CompareOrdinal);
            for (int i = 0; i < keys.Count; i++) declined.Add(new JsonObject().Set("k", keys[i]).Set("u", _declined[keys[i]]));
            root.Set("declinedKeys", declined);
            var snap = new JsonArray();
            for (int i = 0; i < _counterKeys.Count; i++)
            {
                if (_snapshot.TryGetValue(_counterKeys[i], out double v)) snap.Add(new JsonObject().Set("k", _counterKeys[i]).Set("v", v));
            }

            root.Set("snapshot", snap);
            var series = new JsonArray();
            for (int i = 0; i < _series.Count; i++) series.Add(new JsonObject().Set("v", _series[i]));
            root.Set("series", series);
            var reports = new JsonArray();
            for (int i = 0; i < _reports.Count; i++)
            {
                HqReport r = _reports[i];
                var lines = new JsonArray();
                for (int k = 0; k < r.Lines.Count; k++) lines.Add(new JsonObject().Set("t", r.Lines[k]));
                reports.Add(new JsonObject().Set("d", r.Day).Set("m", r.Minute).Set("v", r.Valuation).Set("g", r.Gain).Set("a", r.Actions).Set("o", r.Open).Set("l", lines));
            }

            root.Set("reports", reports);
            var journal = new JsonArray();
            for (int i = 0; i < _journal.Count; i++)
            {
                HqNote n = _journal[i];
                journal.Add(new JsonObject().Set("m", n.Minute).Set("a", (int)n.Area).Set("o", n.Own).Set("t", n.Text));
            }

            root.Set("journal", journal);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            if (!Configured || state == null) return;
            _proposals.Clear();
            _declined.Clear();
            _snapshot.Clear();
            _series.Clear();
            _reports.Clear();
            _journal.Clear();
            Started = state.GetBool("started", false);
            Now = state.GetLong("now", -1);
            Serial = Math.Max(0, state.GetInt("serial", 0));
            TotalActions = Math.Max(0, state.GetInt("actions", 0));
            TotalRaised = Math.Max(0, state.GetInt("raised", 0));
            TotalApproved = Math.Max(0, state.GetInt("approved", 0));
            TotalDeclined = Math.Max(0, state.GetInt("declined", 0));
            TotalLapsed = Math.Max(0, state.GetInt("lapsed", 0));
            TotalFailed = Math.Max(0, state.GetInt("failed", 0));
            TotalRefusals = Math.Max(0, state.GetInt("refusals", 0));
            Reviews = Math.Max(0, state.GetInt("reviews", 0));
            ActionsSinceReport = Math.Max(0, state.GetInt("since", 0));
            PliegoSeen = state.GetInt("pliego", -1);
            SnapshotAt = state.GetLong("snapAt", -1);
            RegroupAskedDay = state.GetInt("regroupDay", -1);
            LastGain = state.GetDouble("gain", -1);
            LastAverage = state.GetDouble("avg", 0);
            PastActions = Math.Max(0, state.GetInt("pastActions", 0));
            PastCampaigns = Math.Max(0, state.GetInt("pastCampaigns", 0));
            Inherited = state.GetBool("inherited", false);
            JsonArray areas = state.GetArray("areas", true);
            for (int i = 0; i < AreaCount; i++)
            {
                JsonObject o = areas != null && i < areas.Count ? areas[i].AsObject() : null;
                _delegated[i] = o != null ? o.GetBool("on", false) : _areas[i] != null && _areas[i].Default;
                _actions[i] = o != null ? Math.Max(0, o.GetInt("n", 0)) : 0;
                _refusal[i] = o != null ? o.GetString("r", string.Empty) : string.Empty;
            }

            JsonArray proposals = state.GetArray("proposals", true);
            for (int i = 0; proposals != null && i < proposals.Count; i++)
            {
                JsonObject o = proposals[i].AsObject();
                int area = o.GetInt("a", 0);
                if (area < 0 || area >= AreaCount) continue;
                var p = new HqProposal(o.GetInt("n", 0), (StaffArea)area, o.GetString("x", string.Empty), o.GetString("t", string.Empty), o.GetString("tx", string.Empty),
                    o.GetString("rs", string.Empty), o.GetLong("at", 0))
                {
                    Status = (HqProposalStatus)Math.Max(0, Math.Min(4, o.GetInt("s", 0))),
                    ResolvedAt = o.GetLong("ra", -1),
                    Result = o.GetString("r", string.Empty),
                };
                _proposals.Add(p);
            }

            JsonArray declined = state.GetArray("declinedKeys", true);
            for (int i = 0; declined != null && i < declined.Count; i++)
            {
                JsonObject o = declined[i].AsObject();
                string k = o.GetString("k", string.Empty);
                if (k.Length > 0) _declined[k] = o.GetLong("u", 0);
            }

            JsonArray snap = state.GetArray("snapshot", true);
            for (int i = 0; snap != null && i < snap.Count; i++)
            {
                JsonObject o = snap[i].AsObject();
                string k = o.GetString("k", string.Empty);
                if (_counterKeys.Contains(k)) _snapshot[k] = o.GetDouble("v", 0);
            }

            JsonArray series = state.GetArray("series", true);
            for (int i = 0; series != null && i < series.Count && _series.Count < Office.SeriesDays; i++) _series.Add(series[i].AsObject().GetDouble("v", 0));
            JsonArray reports = state.GetArray("reports", true);
            for (int i = 0; reports != null && i < reports.Count && _reports.Count < MaxReports; i++)
            {
                JsonObject o = reports[i].AsObject();
                var lines = new List<string>();
                JsonArray l = o.GetArray("l", true);
                for (int k = 0; l != null && k < l.Count; k++) lines.Add(l[k].AsObject().GetString("t", string.Empty));
                _reports.Add(new HqReport(o.GetInt("d", 0), o.GetLong("m", 0), o.GetDouble("v", 0), o.GetDouble("g", 0), o.GetInt("a", 0), o.GetInt("o", 0), lines));
            }

            JsonArray journal = state.GetArray("journal", true);
            for (int i = 0; journal != null && i < journal.Count && _journal.Count < MaxJournal; i++)
            {
                JsonObject o = journal[i].AsObject();
                int area = Math.Max(0, Math.Min(AreaCount - 1, o.GetInt("a", 0)));
                _journal.Add(new HqNote(o.GetLong("m", 0), (StaffArea)area, o.GetBool("o", false), o.GetString("t", string.Empty)));
            }

            Touch();
        }

        public void WriteStateHash(StateHasher hasher)
        {
            if (!Configured) return;
            hasher.Add(Started).Add(Now).Add(Serial).Add(TotalActions).Add(TotalRaised).Add(TotalApproved).Add(TotalDeclined).Add(TotalLapsed).Add(TotalFailed)
                .Add(TotalRefusals).Add(Reviews).Add(ActionsSinceReport).Add(PliegoSeen).Add(SnapshotAt).Add(RegroupAskedDay).Add(LastGain).Add(LastAverage)
                .Add(PastActions).Add(PastCampaigns).Add(Inherited);
            for (int i = 0; i < AreaCount; i++) hasher.Add(_delegated[i]).Add(_actions[i]).Add(_refusal[i]);
            hasher.Add(_proposals.Count);
            for (int i = 0; i < _proposals.Count; i++)
            {
                HqProposal p = _proposals[i];
                hasher.Add(p.Number).Add((int)p.Area).Add(p.Key).Add(p.RaisedAt).Add((int)p.Status).Add(p.ResolvedAt);
            }

            var keys = new List<string>(_declined.Keys);
            keys.Sort(string.CompareOrdinal);
            for (int i = 0; i < keys.Count; i++) hasher.Add(keys[i]).Add(_declined[keys[i]]);
            for (int i = 0; i < _counterKeys.Count; i++) hasher.Add(_snapshot.TryGetValue(_counterKeys[i], out double v) ? v : -1);
            hasher.Add(_series.Count);
            for (int i = 0; i < _series.Count; i++) hasher.Add(_series[i]);
            hasher.Add(_reports.Count).Add(_journal.Count);
        }

        // ---------------------------------------------------------------- Legado del repliegue

        public JsonObject CaptureLegacy()
        {
            if (!Configured) return null;
            var areas = new JsonArray();
            for (int i = 0; i < AreaCount; i++) areas.Add(new JsonObject().Set("on", _delegated[i]));
            return new JsonObject().Set("areas", areas).Set("actions", PastActions + TotalActions).Set("campaigns", PastCampaigns + (Started ? 1 : 0));
        }

        /// <summary>Recibe las delegaciones y los totales; propuestas, partes y diario no pasan.</summary>
        public void ApplyLegacy(JsonObject legacy)
        {
            if (!Configured || legacy == null) return;
            JsonArray areas = legacy.GetArray("areas", true);
            for (int i = 0; areas != null && i < AreaCount && i < areas.Count; i++) _delegated[i] = areas[i].AsObject().GetBool("on", _delegated[i]);
            PastActions = Math.Max(0, legacy.GetInt("actions", 0));
            PastCampaigns = Math.Max(0, legacy.GetInt("campaigns", 0));
            Inherited = true;
            Touch();
        }
    }
}
