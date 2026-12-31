using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Alerts;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Endurance;
using Retaguardia.Combat.Evacuation;
using Retaguardia.Combat.Fatigue;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Combat.Operations
{
    /// <summary>Competencias que el mando puede delegar en la Jefatura de Operaciones (0.0.55).</summary>
    public enum FrontDelegation : byte
    {
        /// <summary>DISPOSITIVO: postura de cada sector según su tensión y la amenaza.</summary>
        Device = 0,

        /// <summary>FUERZAS: rotación de escuadras agotadas, bajas cubiertas y escuadras de refuerzo.</summary>
        Forces = 1,

        /// <summary>OBRAS: construcción de las posiciones que faltan en los sectores sin presión extrema.</summary>
        Works = 2,

        /// <summary>REPLIEGUE: saca del depósito de un sector en ROJO con riesgo de caída.</summary>
        Withdrawal = 3,
    }

    /// <summary>Medida que la Jefatura toma o propone en un sector.</summary>
    public enum OperationsMeasure : byte
    {
        Posture = 0,
        Rotation = 1,
        Replace = 2,
        Form = 3,
        Build = 4,
        DepotLift = 5,

        /// <summary>Evacuación total: solo la ordena el mando; la Jefatura la propone.</summary>
        Evacuate = 6,
    }

    /// <summary>Situación de una propuesta al mando.</summary>
    public enum ProposalStatus : byte
    {
        Open = 0,
        Approved = 1,
        Declined = 2,
        Lapsed = 3,
        Failed = 4,
    }

    /// <summary>Clase de anotación del diario de operaciones.</summary>
    public enum OperationsEntryKind : byte
    {
        Measure = 0,
        Proposal = 1,
        Approved = 2,
        Declined = 3,
        Lapsed = 4,
        Refused = 5,
        Delegation = 6,
        Veto = 7,
        Assessment = 8,
        Report = 9,
    }

    /// <summary>Lo que la Jefatura lleva de un sector: tensión, dispositivo y libro de 24 h.</summary>
    public sealed class SectorOperations
    {
        internal SectorOperations(FrontSector front)
        {
            Front = front;
        }

        public FrontSector Front { get; }

        public string Callsign => Front.Callsign;

        /// <summary>Tensión del sector (0–100).</summary>
        public int Tension { get; internal set; }

        /// <summary>Puntos de cada factor de tensión en el último minuto.</summary>
        public int[] Parts { get; } = new int[5];

        /// <summary>Paso de cada factor en el último minuto.</summary>
        public int[] Steps { get; } = new int[5];

        /// <summary>Postura que la Jefatura sabe vigente (la que fijó o la que encontró).</summary>
        public SectorPosture Known { get; internal set; }

        /// <summary>Minuto hasta el que la Jefatura no toca la postura del sector por orden del mando.</summary>
        public long VetoUntil { get; internal set; } = -1;

        /// <summary>Minuto desde el que el sector pide menos postura de la vigente (-1 si no).</summary>
        public long CalmSince { get; internal set; } = -1;

        /// <summary>Primer minuto en que cabe otra medida o propuesta de cada clase.</summary>
        internal long[] Next { get; } = new long[FrontOperationsState.MeasureCount];

        // Libro desde el último corte del parte diario.
        internal int[] StatusMinutes { get; } = new int[4];

        internal long TensionSum { get; set; }

        internal int TensionMinutes { get; set; }

        internal int TensionMax { get; set; }

        internal long FiredBase { get; set; }

        internal int ContactsBase { get; set; }

        internal int CloseBase { get; set; }

        internal long InfectedBase { get; set; }

        internal int Killed { get; set; }

        internal int Wounded { get; set; }

        internal int Alerts { get; set; }

        /// <summary>Tensión media desde el corte.</summary>
        public int MeanTension => TensionMinutes > 0 ? (int)Math.Round((double)TensionSum / TensionMinutes) : Tension;
    }

    /// <summary>Propuesta de la Jefatura al mando.</summary>
    public sealed class OperationsProposal
    {
        internal OperationsProposal(int number, SectorOperations sector, OperationsMeasure measure, int arg)
        {
            Number = number;
            Sector = sector;
            Measure = measure;
            Arg = arg;
        }

        public int Number { get; }

        public SectorOperations Sector { get; }

        public OperationsMeasure Measure { get; }

        /// <summary>Postura pedida o posición a construir (índice).</summary>
        public int Arg { get; }

        public string Text { get; internal set; } = string.Empty;

        public string Reason { get; internal set; } = string.Empty;

        public long RaisedAt { get; internal set; }

        public ProposalStatus Status { get; internal set; }

        public long ResolvedAt { get; internal set; } = -1;

        public string Result { get; internal set; } = string.Empty;

        public bool IsOpen => Status == ProposalStatus.Open;
    }

    /// <summary>Anotación del diario de operaciones.</summary>
    public sealed class OperationsEntry
    {
        public OperationsEntry(long minute, OperationsEntryKind kind, string text)
        {
            Minute = minute;
            Kind = kind;
            Text = text ?? string.Empty;
        }

        public long Minute { get; }

        public OperationsEntryKind Kind { get; }

        public string Text { get; }
    }

    /// <summary>Fila de un sector en el parte diario de operaciones.</summary>
    public sealed class OperationsReportRow
    {
        public string Callsign { get; internal set; } = string.Empty;

        public SectorStatus Status { get; internal set; }

        /// <summary>Minutos en VERDE, ÁMBAR, ROJO y CAÍDO.</summary>
        public int[] Minutes { get; } = new int[4];

        public int MeanTension { get; internal set; }

        public int MaxTension { get; internal set; }

        public long Fired { get; internal set; }

        public int Contacts { get; internal set; }

        public int Close { get; internal set; }

        public long Infected { get; internal set; }

        public int Killed { get; internal set; }

        public int Wounded { get; internal set; }

        public int Alerts { get; internal set; }
    }

    /// <summary>Parte diario de operaciones del frente (o parte inmediato pedido por el mando).</summary>
    public sealed class OperationsReport
    {
        private readonly List<OperationsReportRow> _rows = new List<OperationsReportRow>();

        public long Day { get; internal set; }

        public long Minute { get; internal set; }

        public bool Immediate { get; internal set; }

        public FrontAssessment Assessment { get; internal set; }

        public int Index { get; internal set; }

        /// <summary>Índice del frente 24 h antes (-1 sin dato).</summary>
        public int Previous { get; internal set; } = -1;

        public long Fired { get; internal set; }

        public long Boxes { get; internal set; }

        public int Contacts { get; internal set; }

        public int Close { get; internal set; }

        public long Infected { get; internal set; }

        public int Killed { get; internal set; }

        public int Wounded { get; internal set; }

        public int Alerts { get; internal set; }

        public int Falls { get; internal set; }

        public int Measures { get; internal set; }

        public int Proposals { get; internal set; }

        public int Open { get; internal set; }

        public string Worst { get; internal set; } = string.Empty;

        public string Text { get; internal set; } = string.Empty;

        public IReadOnlyList<OperationsReportRow> Rows => _rows;

        internal List<OperationsReportRow> RowList => _rows;
    }

    /// <summary>
    /// Jefatura de Operaciones del frente (0.0.55, cierre de la fase 4). Con el enlace del perímetro valora
    /// cada minuto la tensión de cada sector (estado, tiempo de combate, amenaza, plantillas y fatiga, con
    /// los pesos de tension.json) y la del frente (60 % el sector más tenso y 40 % la media), con la
    /// valoración de assessment.json, que cambia cuando el nuevo escalón se mantiene 30 minutos. Cada 30
    /// minutos decide, sector por sector, las medidas que pide su situación: postura, rotación, bajas
    /// cubiertas, escuadra de refuerzo, posiciones por construir, saca del depósito y evacuación total.
    /// Las de una competencia delegada las toma ella; las demás, y siempre la evacuación total, las propone
    /// al mando, que las aprueba o desestima. Una postura que el mando cambia queda vetada 24 h. Lleva el
    /// libro de cada sector desde las 0600 y da el parte diario de operaciones con el consumo, los
    /// contactos, las bajas, las alertas, el tiempo en cada estado y la tendencia. Se guarda la delegación,
    /// la tensión, los vetos, los plazos, las propuestas, el diario, los partes y el libro (<c>cmb.operations</c>).
    /// </summary>
    public sealed class FrontOperationsState : ISaveParticipant, IStateHashContributor
    {
        public const string Callsign = "JEFATURA DE OPERACIONES";

        public const int MeasureCount = 7;

        public const int DelegationCount = 4;

        public const int ReportHour = 6;

        /// <summary>Minutos entre dos repasos de medidas.</summary>
        public const int ReviewMinutes = 30;

        /// <summary>Minutos que un escalón nuevo de la valoración tiene que mantenerse.</summary>
        public const int AssessmentHold = 30;

        /// <summary>Minutos de calma antes de bajar un grado la postura.</summary>
        public const int CalmMinutes = 720;

        /// <summary>Minutos que dura el veto del mando sobre la postura de un sector.</summary>
        public const int VetoMinutes = 1440;

        /// <summary>Minutos sin volver a proponer una medida desestimada.</summary>
        public const int DeclineMinutes = 720;

        public const int JournalCap = 40;

        public const int ProposalCap = 40;

        public const int OpenCap = 12;

        /// <summary>Carga mínima del depósito (kg, sin la reserva de combate) para que la saca merezca la columna.</summary>
        public const double MinLiftKg = 150;

        public const int ReportCap = 14;

        private readonly List<SectorOperations> _sectors = new List<SectorOperations>();
        private readonly List<OperationsProposal> _proposals = new List<OperationsProposal>();
        private readonly List<OperationsEntry> _journal = new List<OperationsEntry>();
        private readonly List<OperationsReport> _reports = new List<OperationsReport>();
        private readonly bool[] _delegated = new bool[DelegationCount];
        private readonly int[] _ring = new int[24];
        private readonly long[] _assessmentMinutes = new long[4];

        public FrontOperationsState(GameCatalog catalog, PerimeterState perimeter, GarrisonState garrison, SectorIntegrityState integrity, AmmunitionState ammo,
            EnduranceState endurance, ThreatState threat, FatigueState fatigue, FrontAlertState alerts, EvacuationState evacuation)
        {
            Catalog = catalog;
            Perimeter = perimeter;
            Garrison = garrison;
            Integrity = integrity;
            Ammo = ammo;
            Endurance = endurance;
            Threat = threat;
            Fatigue = fatigue;
            Alerts = alerts;
            Evacuation = evacuation;
            if (catalog != null)
            {
                foreach (SquadDefinition d in catalog.Squads)
                {
                    if (d.Kind == SquadKind.Rifle && d.Unlock.Length == 0 && (Reinforcement == null || d.Order < Reinforcement.Order)) Reinforcement = d;
                }

                foreach (EvacuationPlanDefinition p in catalog.EvacuationPlans)
                {
                    if (p.Depot && p.Withdraw == EvacuationScope.None && !p.Cede && (DepotPlan == null || p.Order < DepotPlan.Order)) DepotPlan = p;
                    if (p.Cede && (FullPlan == null || p.Order < FullPlan.Order)) FullPlan = p;
                }
            }
        }

        public GameCatalog Catalog { get; }

        public PerimeterState Perimeter { get; }

        public GarrisonState Garrison { get; }

        public SectorIntegrityState Integrity { get; }

        public AmmunitionState Ammo { get; }

        public EnduranceState Endurance { get; }

        public ThreatState Threat { get; }

        public FatigueState Fatigue { get; }

        public FrontAlertState Alerts { get; }

        public EvacuationState Evacuation { get; }

        /// <summary>Escuadra que forma la Jefatura de refuerzo (fusileros).</summary>
        public SquadDefinition Reinforcement { get; }

        /// <summary>Plan de saca del depósito que ordena la Jefatura.</summary>
        public EvacuationPlanDefinition DepotPlan { get; }

        /// <summary>Plan de evacuación total que propone al mando.</summary>
        public EvacuationPlanDefinition FullPlan { get; }

        public bool Configured => Catalog != null && Catalog.FrontAssessments.Count > 0 && Catalog.TensionFactors.Count > 0 && Perimeter != null && Garrison != null && Integrity != null;

        /// <summary>En servicio desde el enlace del perímetro.</summary>
        public bool Active { get; internal set; }

        public long Now { get; internal set; }

        public IReadOnlyList<SectorOperations> Sectors => _sectors;

        public IReadOnlyList<OperationsProposal> Proposals => _proposals;

        public IReadOnlyList<OperationsEntry> Journal => _journal;

        public IReadOnlyList<OperationsReport> Reports => _reports;

        /// <summary>Índice de tensión del frente (0–100).</summary>
        public int Index { get; internal set; }

        /// <summary>Valoración vigente del frente.</summary>
        public FrontAssessment Assessment { get; internal set; }

        /// <summary>Escalón al que apunta el índice y desde cuándo (para la permanencia).</summary>
        public FrontAssessment Pending { get; internal set; }

        public long PendingSince { get; internal set; } = -1;

        /// <summary>Sector más tenso en el último minuto.</summary>
        public SectorOperations Worst { get; internal set; }

        public int NextProposal { get; internal set; } = 1;

        public bool ReportRequested { get; internal set; }

        /// <summary>Horas registradas en el anillo del índice (hasta 24).</summary>
        public int RingHours { get; internal set; }

        // Bases del libro del frente desde el corte.
        internal long BoxesBase { get; set; }

        internal int FallsBase { get; set; }

        internal int DayMeasures { get; set; }

        internal int DayProposals { get; set; }

        internal int DayAlerts { get; set; }

        /// <summary>Último número de alerta contado en el libro.</summary>
        internal int AlertSeen { get; set; }

        /// <summary>Hora de campaña (s) de la última baja contada en el libro.</summary>
        internal long CasualtySeen { get; set; } = -1;

        public int TotalMeasures { get; internal set; }

        private readonly int[] _measuresBy = new int[MeasureCount];

        /// <summary>Medidas cursadas por la Jefatura de una clase desde el enlace.</summary>
        public int MeasuresOf(OperationsMeasure m) => (int)m >= 0 && (int)m < MeasureCount ? _measuresBy[(int)m] : 0;

        internal void CountMeasure(OperationsMeasure m)
        {
            TotalMeasures++;
            DayMeasures++;
            if ((int)m >= 0 && (int)m < MeasureCount) _measuresBy[(int)m]++;
        }

        public int TotalProposals { get; internal set; }

        public int TotalApproved { get; internal set; }

        public int TotalDeclined { get; internal set; }

        public int TotalLapsed { get; internal set; }

        public int TotalRefused { get; internal set; }

        public int TotalVetoes { get; internal set; }

        public int TotalChanges { get; internal set; }

        public int TotalReports { get; internal set; }

        public int Revision { get; private set; }

        public void Touch() => Revision++;

        public bool IsDelegated(FrontDelegation d) => (int)d >= 0 && (int)d < _delegated.Length && _delegated[(int)d];

        internal void SetDelegated(FrontDelegation d, bool on) => _delegated[(int)d] = on;

        /// <summary>Minutos del frente en cada escalón de la valoración desde el enlace.</summary>
        public long MinutesIn(FrontAssessment level) => (int)level >= 0 && (int)level < _assessmentMinutes.Length ? _assessmentMinutes[(int)level] : 0;

        internal void CountMinute(FrontAssessment level) => _assessmentMinutes[(int)level]++;

        /// <summary>Índice del frente hace <paramref name="hoursAgo"/> horas (-1 sin dato).</summary>
        public int IndexAgo(int hoursAgo, long hour)
        {
            if (hoursAgo <= 0 || hoursAgo > 24 || hoursAgo > RingHours) return -1;
            long h = hour - hoursAgo;
            if (h < 0) return -1;
            return _ring[(int)(h % 24)];
        }

        internal void RecordHour(long hour, int index)
        {
            _ring[(int)(hour % 24)] = index;
            if (RingHours < 24) RingHours++;
        }

        /// <summary>Competencia de la que depende una medida (-1: solo el mando).</summary>
        public static int DelegationOf(OperationsMeasure m)
        {
            switch (m)
            {
                case OperationsMeasure.Posture: return (int)FrontDelegation.Device;
                case OperationsMeasure.Rotation:
                case OperationsMeasure.Replace:
                case OperationsMeasure.Form: return (int)FrontDelegation.Forces;
                case OperationsMeasure.Build: return (int)FrontDelegation.Works;
                case OperationsMeasure.DepotLift: return (int)FrontDelegation.Withdrawal;
                default: return -1;
            }
        }

        public bool Delegates(OperationsMeasure m)
        {
            int d = DelegationOf(m);
            return d >= 0 && _delegated[d];
        }

        public SectorOperations Of(FrontSector s) => s != null && s.Index >= 0 && s.Index < _sectors.Count && _sectors[s.Index].Front == s ? _sectors[s.Index] : null;

        public SectorOperations Find(string sectorId)
        {
            for (int i = 0; i < _sectors.Count; i++) if (_sectors[i].Front.Sector.Id == sectorId) return _sectors[i];
            return null;
        }

        public OperationsProposal FindProposal(int number)
        {
            for (int i = 0; i < _proposals.Count; i++) if (_proposals[i].Number == number) return _proposals[i];
            return null;
        }

        public OperationsProposal OpenOf(SectorOperations s, OperationsMeasure m)
        {
            for (int i = 0; i < _proposals.Count; i++)
            {
                OperationsProposal p = _proposals[i];
                if (p.IsOpen && p.Sector == s && p.Measure == m) return p;
            }

            return null;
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

        internal void Bind()
        {
            if (_sectors.Count == Perimeter.Sectors.Count) return;
            _sectors.Clear();
            for (int i = 0; i < Perimeter.Sectors.Count; i++) _sectors.Add(new SectorOperations(Perimeter.Sectors[i]) { Known = Perimeter.Sectors[i].Posture });
        }

        internal OperationsProposal Propose(SectorOperations s, OperationsMeasure m, int arg, string text, string reason, long now)
        {
            var p = new OperationsProposal(NextProposal++, s, m, arg) { Text = text, Reason = reason, RaisedAt = now };
            _proposals.Insert(0, p);
            Trim();
            TotalProposals++;
            DayProposals++;
            Touch();
            return p;
        }

        internal void Close(OperationsProposal p, ProposalStatus status, long now, string result)
        {
            p.Status = status;
            p.ResolvedAt = now;
            p.Result = result ?? string.Empty;
            switch (status)
            {
                case ProposalStatus.Approved: TotalApproved++; break;
                case ProposalStatus.Declined: TotalDeclined++; break;
                case ProposalStatus.Lapsed: TotalLapsed++; break;
                case ProposalStatus.Failed: TotalRefused++; break;
            }

            Trim();
            Touch();
        }

        private void Trim()
        {
            // Las abiertas no se descartan; de las cerradas, las más antiguas.
            for (int i = _proposals.Count - 1; i >= 0 && _proposals.Count > ProposalCap; i--) if (!_proposals[i].IsOpen) _proposals.RemoveAt(i);
        }

        internal void Record(long minute, OperationsEntryKind kind, string text)
        {
            _journal.Insert(0, new OperationsEntry(minute, kind, text));
            while (_journal.Count > JournalCap) _journal.RemoveAt(_journal.Count - 1);
            Touch();
        }

        internal void AddReport(OperationsReport r)
        {
            _reports.Insert(0, r);
            while (_reports.Count > ReportCap) _reports.RemoveAt(_reports.Count - 1);
            Touch();
        }

        // ---------------------------------------------------------------- Textos

        public static string DelegationName(FrontDelegation d)
        {
            switch (d)
            {
                case FrontDelegation.Device: return "DISPOSITIVO";
                case FrontDelegation.Forces: return "FUERZAS";
                case FrontDelegation.Works: return "OBRAS";
                default: return "REPLIEGUE";
            }
        }

        public static string DelegationText(FrontDelegation d)
        {
            switch (d)
            {
                case FrontDelegation.Device: return "POSTURA DE CADA SECTOR: REFORZADA EN TENSIÓN O AMENAZA ALTA, MÁXIMA EN ROJO, HORDA O TENSIÓN CRÍTICA; BAJA UN GRADO TRAS 12 H DE CALMA";
                case FrontDelegation.Forces: return "ROTACIÓN AUTOMÁTICA CON ESCUADRAS AGOTADAS, BAJAS CUBIERTAS SIN REPOSICIÓN AUTOMÁTICA Y ESCUADRA DE FUSILEROS DE REFUERZO EN SECTORES TENSOS CON PLAZA LIBRE";
                case FrontDelegation.Works: return "CONSTRUCCIÓN DE LAS POSICIONES QUE FALTAN EN LOS SECTORES QUE NO ESTÁN EN ROJO";
                default: return "SACA DEL DEPÓSITO DE UN SECTOR EN ROJO CON RIESGO DE CAÍDA. LA EVACUACIÓN TOTAL SIEMPRE LA ORDENA EL MANDO";
            }
        }

        public static string MeasureName(OperationsMeasure m)
        {
            switch (m)
            {
                case OperationsMeasure.Posture: return "POSTURA";
                case OperationsMeasure.Rotation: return "ROTACIÓN";
                case OperationsMeasure.Replace: return "BAJAS";
                case OperationsMeasure.Form: return "REFUERZO";
                case OperationsMeasure.Build: return "OBRAS";
                case OperationsMeasure.DepotLift: return "DEPÓSITO";
                default: return "EVACUACIÓN";
            }
        }

        public static string StatusName(ProposalStatus s)
        {
            switch (s)
            {
                case ProposalStatus.Open: return "PENDIENTE";
                case ProposalStatus.Approved: return "APROBADA";
                case ProposalStatus.Declined: return "DESESTIMADA";
                case ProposalStatus.Lapsed: return "SIN OBJETO";
                default: return "NO CURSADA";
            }
        }

        public string AssessmentName(FrontAssessment level)
        {
            FrontAssessmentDefinition d = Catalog != null ? Catalog.AssessmentOf(level) : null;
            return d != null ? d.Name : level.ToString().ToUpperInvariant();
        }

        /// <summary>El mismo texto que <see cref="Breakdown"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.85).</summary>
        public TextComposer AddBreakdown(TextComposer into, SectorOperations s)
        {
            if (s.Front.Fallen) return into.Add("SECTOR CAÍDO");
            int start = into.Length;
            for (int i = 0; i < s.Parts.Length; i++)
            {
                if (s.Parts[i] <= 0) continue;
                TensionFactorDefinition f = Catalog.FactorOf((TensionFactor)i);
                if (into.Length > start) into.Add(" · ");
                if (f != null) into.Add(f.Name);
                else into.AddUpperInvariant(((TensionFactor)i).ToString());
                into.Add(" +").Add(s.Parts[i], "0");
            }

            return into.Length > start ? into : into.Add("SIN FACTORES DE TENSIÓN");
        }

        /// <summary>El nombre de <see cref="AssessmentName"/>, compuesto en <paramref name="into"/> (0.0.85).</summary>
        public TextComposer AddAssessmentName(TextComposer into, FrontAssessment level)
        {
            FrontAssessmentDefinition d = Catalog != null ? Catalog.AssessmentOf(level) : null;
            return d != null ? into.Add(d.Name) : into.AddUpperInvariant(level.ToString());
        }

        /// <summary>"ESTADO +25 · TIEMPO DE COMBATE +10 · AMENAZA +6" (solo los factores que suman).</summary>
        public string Breakdown(SectorOperations s)
        {
            if (s.Front.Fallen) return "SECTOR CAÍDO";
            var sb = new StringBuilder();
            for (int i = 0; i < s.Parts.Length; i++)
            {
                if (s.Parts[i] <= 0) continue;
                TensionFactorDefinition f = Catalog.FactorOf((TensionFactor)i);
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(f != null ? f.Name : ((TensionFactor)i).ToString().ToUpperInvariant()).Append(" +").Append(s.Parts[i].ToString(CultureInfo.InvariantCulture));
            }

            return sb.Length > 0 ? sb.ToString() : "SIN FACTORES DE TENSIÓN";
        }

        public static string Trend(int index, int previous)
        {
            if (previous < 0) return "SIN REFERENCIA";
            int d = index - previous;
            if (d >= 5) return "AL ALZA";
            if (d <= -5) return "A LA BAJA";
            return "SIN CAMBIOS";
        }

        public static string Count(long n) => n.ToString("#,0", CultureInfo.InvariantCulture).Replace(",", " ");

        /// <summary>El mismo texto que <see cref="Count"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.85).</summary>
        public static TextComposer AddCount(TextComposer into, long n)
        {
            int start = into.Length;
            return into.Add(n, "#,0").Replace(start, ',', ' ');
        }

        /// <summary>Cláusula del parte de situación del perímetro.</summary>
        public string SitrepClause()
        {
            if (!Active) return string.Empty;
            var sb = new StringBuilder("JEFATURA DE OPERACIONES: FRENTE ").Append(AssessmentName(Assessment)).Append(" (ÍNDICE ").Append(Index.ToString(CultureInfo.InvariantCulture)).Append(")");
            if (Worst != null && Worst.Tension > 0) sb.Append(", ").Append(Worst.Callsign).Append(" EL MÁS COMPROMETIDO (").Append(Worst.Tension.ToString(CultureInfo.InvariantCulture)).Append(")");
            int open = OpenCount;
            if (open > 0) sb.Append(", ").Append(open.ToString(CultureInfo.InvariantCulture)).Append(open == 1 ? " PROPUESTA PENDIENTE" : " PROPUESTAS PENDIENTES");
            return sb.ToString();
        }

        // ---------------------------------------------------------------- Persistencia

        public string SaveKey => "cmb.operations";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            if (!Active) return root;
            root.Set("active", true).Set("now", Now).Set("index", Index).Set("level", (int)Assessment).Set("pending", (int)Pending).Set("since", PendingSince).Set("next", NextProposal)
                .Set("request", ReportRequested).Set("ring", RingHours).Set("boxes", BoxesBase).Set("falls", FallsBase).Set("dayMeasures", DayMeasures).Set("dayProposals", DayProposals)
                .Set("dayAlerts", DayAlerts).Set("alertSeen", AlertSeen).Set("casualtySeen", CasualtySeen).Set("measures", TotalMeasures).Set("proposals", TotalProposals)
                .Set("approved", TotalApproved).Set("declined", TotalDeclined).Set("lapsed", TotalLapsed).Set("refused", TotalRefused).Set("vetoes", TotalVetoes)
                .Set("changes", TotalChanges).Set("reportCount", TotalReports);
            var delegated = new JsonArray();
            for (int i = 0; i < _delegated.Length; i++) delegated.Add(_delegated[i]);
            var measuresBy = new JsonArray();
            for (int i = 0; i < _measuresBy.Length; i++) measuresBy.Add(_measuresBy[i]);
            root.Set("measuresBy", measuresBy);
            root.Set("delegated", delegated);
            var ring = new JsonArray();
            for (int i = 0; i < _ring.Length; i++) ring.Add(_ring[i]);
            root.Set("hours", ring);
            var minutes = new JsonArray();
            for (int i = 0; i < _assessmentMinutes.Length; i++) minutes.Add(_assessmentMinutes[i]);
            root.Set("levels", minutes);
            var sectors = new JsonArray();
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorOperations s = _sectors[i];
                var o = new JsonObject().Set("id", s.Front.Sector.Id).Set("t", s.Tension).Set("known", (int)s.Known).Set("veto", s.VetoUntil).Set("calm", s.CalmSince)
                    .Set("sum", s.TensionSum).Set("mins", s.TensionMinutes).Set("max", s.TensionMax).Set("fired", s.FiredBase).Set("contacts", s.ContactsBase).Set("close", s.CloseBase)
                    .Set("infected", s.InfectedBase).Set("kia", s.Killed).Set("wia", s.Wounded).Set("alerts", s.Alerts);
                var next = new JsonArray();
                for (int k = 0; k < s.Next.Length; k++) next.Add(s.Next[k]);
                o.Set("nextAt", next);
                var st = new JsonArray();
                for (int k = 0; k < s.StatusMinutes.Length; k++) st.Add(s.StatusMinutes[k]);
                o.Set("status", st);
                var parts = new JsonArray();
                for (int k = 0; k < s.Parts.Length; k++) parts.Add(s.Parts[k] * 10 + s.Steps[k]);
                o.Set("parts", parts);
                sectors.Add(o);
            }

            root.Set("sectors", sectors);
            var proposals = new JsonArray();
            for (int i = 0; i < _proposals.Count; i++)
            {
                OperationsProposal p = _proposals[i];
                proposals.Add(new JsonObject().Set("n", p.Number).Set("s", p.Sector.Front.Sector.Id).Set("m", (int)p.Measure).Set("a", p.Arg).Set("x", p.Text).Set("r", p.Reason)
                    .Set("at", p.RaisedAt).Set("st", (int)p.Status).Set("end", p.ResolvedAt).Set("res", p.Result));
            }

            root.Set("list", proposals);
            var journal = new JsonArray();
            for (int i = 0; i < _journal.Count; i++) journal.Add(new JsonObject().Set("m", _journal[i].Minute).Set("k", (int)_journal[i].Kind).Set("x", _journal[i].Text));
            root.Set("journal", journal);
            var reports = new JsonArray();
            for (int i = 0; i < _reports.Count; i++)
            {
                OperationsReport r = _reports[i];
                var o = new JsonObject().Set("d", r.Day).Set("m", r.Minute).Set("i", r.Immediate).Set("l", (int)r.Assessment).Set("x", r.Index).Set("p", r.Previous).Set("f", r.Fired)
                    .Set("b", r.Boxes).Set("c", r.Contacts).Set("cc", r.Close).Set("inf", r.Infected).Set("k", r.Killed).Set("w", r.Wounded).Set("a", r.Alerts).Set("fa", r.Falls)
                    .Set("me", r.Measures).Set("pr", r.Proposals).Set("op", r.Open).Set("wo", r.Worst).Set("t", r.Text);
                var rows = new JsonArray();
                for (int k = 0; k < r.Rows.Count; k++)
                {
                    OperationsReportRow w = r.Rows[k];
                    rows.Add(new JsonObject().Set("s", w.Callsign).Set("st", (int)w.Status).Set("g", w.Minutes[0]).Set("am", w.Minutes[1]).Set("rd", w.Minutes[2]).Set("fl", w.Minutes[3])
                        .Set("mt", w.MeanTension).Set("xt", w.MaxTension).Set("f", w.Fired).Set("c", w.Contacts).Set("cc", w.Close).Set("inf", w.Infected).Set("k", w.Killed)
                        .Set("w", w.Wounded).Set("a", w.Alerts));
                }

                o.Set("rows", rows);
                reports.Add(o);
            }

            root.Set("reports", reports);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            Active = state.GetBool("active", false);
            _proposals.Clear();
            _journal.Clear();
            _reports.Clear();
            for (int i = 0; i < _delegated.Length; i++) _delegated[i] = false;
            Array.Clear(_ring, 0, _ring.Length);
            Array.Clear(_assessmentMinutes, 0, _assessmentMinutes.Length);
            Array.Clear(_measuresBy, 0, _measuresBy.Length);
            _sectors.Clear();
            Worst = null;
            if (!Active || Perimeter == null)
            {
                Touch();
                return;
            }

            Bind();
            Now = Math.Max(0, state.GetLong("now", 0));
            Index = Math.Max(0, Math.Min(100, state.GetInt("index", 0)));
            Assessment = (FrontAssessment)Math.Max(0, Math.Min(3, state.GetInt("level", 0)));
            Pending = (FrontAssessment)Math.Max(0, Math.Min(3, state.GetInt("pending", 0)));
            PendingSince = state.GetLong("since", -1);
            NextProposal = Math.Max(1, state.GetInt("next", 1));
            ReportRequested = state.GetBool("request", false);
            RingHours = Math.Max(0, Math.Min(24, state.GetInt("ring", 0)));
            BoxesBase = state.GetLong("boxes", 0);
            FallsBase = state.GetInt("falls", 0);
            DayMeasures = Math.Max(0, state.GetInt("dayMeasures", 0));
            DayProposals = Math.Max(0, state.GetInt("dayProposals", 0));
            DayAlerts = Math.Max(0, state.GetInt("dayAlerts", 0));
            AlertSeen = Math.Max(0, state.GetInt("alertSeen", 0));
            CasualtySeen = state.GetLong("casualtySeen", -1);
            TotalMeasures = Math.Max(0, state.GetInt("measures", 0));
            JsonArray measuresBy = state.GetArray("measuresBy", true);
            for (int i = 0; i < _measuresBy.Length; i++) _measuresBy[i] = measuresBy != null && i < measuresBy.Count ? Math.Max(0, measuresBy[i].AsInt()) : 0;
            TotalProposals = Math.Max(0, state.GetInt("proposals", 0));
            TotalApproved = Math.Max(0, state.GetInt("approved", 0));
            TotalDeclined = Math.Max(0, state.GetInt("declined", 0));
            TotalLapsed = Math.Max(0, state.GetInt("lapsed", 0));
            TotalRefused = Math.Max(0, state.GetInt("refused", 0));
            TotalVetoes = Math.Max(0, state.GetInt("vetoes", 0));
            TotalChanges = Math.Max(0, state.GetInt("changes", 0));
            TotalReports = Math.Max(0, state.GetInt("reportCount", 0));
            JsonArray delegated = state.GetArray("delegated", true);
            for (int i = 0; i < delegated.Count && i < _delegated.Length; i++) _delegated[i] = delegated[i].AsBool();
            JsonArray ring = state.GetArray("hours", true);
            for (int i = 0; i < ring.Count && i < _ring.Length; i++) _ring[i] = ring[i].AsInt();
            JsonArray levels = state.GetArray("levels", true);
            for (int i = 0; i < levels.Count && i < _assessmentMinutes.Length; i++) _assessmentMinutes[i] = Math.Max(0, levels[i].AsLong());
            JsonArray sectors = state.GetArray("sectors", true);
            for (int i = 0; i < sectors.Count; i++)
            {
                JsonObject o = sectors[i].AsObject();
                SectorOperations s = Find(o.GetString("id", string.Empty));
                if (s == null)
                {
                    context?.Warn("SECTOR DE LA JEFATURA DE OPERACIONES DESCONOCIDO AL CARGAR: " + o.GetString("id", string.Empty));
                    continue;
                }

                s.Tension = Math.Max(0, Math.Min(100, o.GetInt("t", 0)));
                s.Known = (SectorPosture)Math.Max(0, Math.Min((int)SectorPosture.Maximum, o.GetInt("known", 0)));
                s.VetoUntil = o.GetLong("veto", -1);
                s.CalmSince = o.GetLong("calm", -1);
                s.TensionSum = Math.Max(0, o.GetLong("sum", 0));
                s.TensionMinutes = Math.Max(0, o.GetInt("mins", 0));
                s.TensionMax = Math.Max(0, o.GetInt("max", 0));
                s.FiredBase = o.GetLong("fired", 0);
                s.ContactsBase = o.GetInt("contacts", 0);
                s.CloseBase = o.GetInt("close", 0);
                s.InfectedBase = o.GetLong("infected", 0);
                s.Killed = Math.Max(0, o.GetInt("kia", 0));
                s.Wounded = Math.Max(0, o.GetInt("wia", 0));
                s.Alerts = Math.Max(0, o.GetInt("alerts", 0));
                JsonArray next = o.GetArray("nextAt", true);
                for (int k = 0; k < next.Count && k < s.Next.Length; k++) s.Next[k] = next[k].AsLong();
                JsonArray st = o.GetArray("status", true);
                for (int k = 0; k < st.Count && k < s.StatusMinutes.Length; k++) s.StatusMinutes[k] = Math.Max(0, st[k].AsInt());
                JsonArray parts = o.GetArray("parts", true);
                for (int k = 0; k < parts.Count && k < s.Parts.Length; k++)
                {
                    int v = Math.Max(0, parts[k].AsInt());
                    s.Parts[k] = v / 10;
                    s.Steps[k] = v % 10;
                }
            }

            JsonArray list = state.GetArray("list", true);
            for (int i = 0; i < list.Count; i++)
            {
                JsonObject o = list[i].AsObject();
                SectorOperations s = Find(o.GetString("s", string.Empty));
                int m = o.GetInt("m", -1);
                if (s == null || m < 0 || m >= MeasureCount)
                {
                    context?.Warn("PROPUESTA DE LA JEFATURA DE OPERACIONES DESCARTADA AL CARGAR: " + o.GetString("x", string.Empty));
                    continue;
                }

                var p = new OperationsProposal(Math.Max(1, o.GetInt("n", 1)), s, (OperationsMeasure)m, o.GetInt("a", 0))
                {
                    Text = o.GetString("x", string.Empty), Reason = o.GetString("r", string.Empty), RaisedAt = o.GetLong("at", 0),
                    Status = (ProposalStatus)Math.Max(0, Math.Min((int)ProposalStatus.Failed, o.GetInt("st", 0))), ResolvedAt = o.GetLong("end", -1), Result = o.GetString("res", string.Empty),
                };
                NextProposal = Math.Max(NextProposal, p.Number + 1);
                _proposals.Add(p);
            }

            JsonArray journal = state.GetArray("journal", true);
            for (int i = 0; i < journal.Count && _journal.Count < JournalCap; i++)
            {
                JsonObject o = journal[i].AsObject();
                _journal.Add(new OperationsEntry(o.GetLong("m", 0), (OperationsEntryKind)Math.Max(0, Math.Min((int)OperationsEntryKind.Report, o.GetInt("k", 0))), o.GetString("x", string.Empty)));
            }

            JsonArray reports = state.GetArray("reports", true);
            for (int i = 0; i < reports.Count && _reports.Count < ReportCap; i++)
            {
                JsonObject o = reports[i].AsObject();
                var r = new OperationsReport
                {
                    Day = o.GetLong("d", 0), Minute = o.GetLong("m", 0), Immediate = o.GetBool("i", false), Assessment = (FrontAssessment)Math.Max(0, Math.Min(3, o.GetInt("l", 0))),
                    Index = o.GetInt("x", 0), Previous = o.GetInt("p", -1), Fired = o.GetLong("f", 0), Boxes = o.GetLong("b", 0), Contacts = o.GetInt("c", 0), Close = o.GetInt("cc", 0),
                    Infected = o.GetLong("inf", 0), Killed = o.GetInt("k", 0), Wounded = o.GetInt("w", 0), Alerts = o.GetInt("a", 0), Falls = o.GetInt("fa", 0),
                    Measures = o.GetInt("me", 0), Proposals = o.GetInt("pr", 0), Open = o.GetInt("op", 0), Worst = o.GetString("wo", string.Empty), Text = o.GetString("t", string.Empty),
                };
                JsonArray rows = o.GetArray("rows", true);
                for (int k = 0; k < rows.Count; k++)
                {
                    JsonObject w = rows[k].AsObject();
                    var row = new OperationsReportRow
                    {
                        Callsign = w.GetString("s", string.Empty), Status = (SectorStatus)Math.Max(0, Math.Min((int)SectorStatus.Fallen, w.GetInt("st", 0))), MeanTension = w.GetInt("mt", 0),
                        MaxTension = w.GetInt("xt", 0), Fired = w.GetLong("f", 0), Contacts = w.GetInt("c", 0), Close = w.GetInt("cc", 0), Infected = w.GetLong("inf", 0),
                        Killed = w.GetInt("k", 0), Wounded = w.GetInt("w", 0), Alerts = w.GetInt("a", 0),
                    };
                    row.Minutes[0] = w.GetInt("g", 0);
                    row.Minutes[1] = w.GetInt("am", 0);
                    row.Minutes[2] = w.GetInt("rd", 0);
                    row.Minutes[3] = w.GetInt("fl", 0);
                    r.RowList.Add(row);
                }

                _reports.Add(r);
            }

            int worst = -1;
            for (int i = 0; i < _sectors.Count; i++)
            {
                if (_sectors[i].Tension > worst)
                {
                    worst = _sectors[i].Tension;
                    Worst = _sectors[i];
                }
            }

            Touch();
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Active);
            if (!Active) return;
            hasher.Add(Now).Add(Index).Add((int)Assessment).Add((int)Pending).Add(PendingSince).Add(NextProposal).Add(ReportRequested).Add(RingHours).Add(BoxesBase).Add(FallsBase)
                .Add(DayMeasures).Add(DayProposals).Add(DayAlerts).Add(AlertSeen).Add(CasualtySeen).Add(TotalMeasures).Add(TotalProposals).Add(TotalApproved).Add(TotalDeclined)
                .Add(TotalLapsed).Add(TotalRefused).Add(TotalVetoes).Add(TotalChanges).Add(TotalReports);
            for (int i = 0; i < _delegated.Length; i++) hasher.Add(_delegated[i]);
            for (int i = 0; i < _measuresBy.Length; i++) hasher.Add(_measuresBy[i]);
            for (int i = 0; i < _ring.Length; i++) hasher.Add(_ring[i]);
            for (int i = 0; i < _assessmentMinutes.Length; i++) hasher.Add(_assessmentMinutes[i]);
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorOperations s = _sectors[i];
                hasher.Add(s.Front.Sector.Id).Add(s.Tension).Add((int)s.Known).Add(s.VetoUntil).Add(s.CalmSince).Add(s.TensionSum).Add(s.TensionMinutes).Add(s.TensionMax)
                    .Add(s.FiredBase).Add(s.ContactsBase).Add(s.CloseBase).Add(s.InfectedBase).Add(s.Killed).Add(s.Wounded).Add(s.Alerts);
                for (int k = 0; k < s.Next.Length; k++) hasher.Add(s.Next[k]);
                for (int k = 0; k < s.StatusMinutes.Length; k++) hasher.Add(s.StatusMinutes[k]);
                for (int k = 0; k < s.Parts.Length; k++) hasher.Add(s.Parts[k]).Add(s.Steps[k]);
            }

            hasher.Add(_proposals.Count);
            for (int i = 0; i < _proposals.Count; i++)
            {
                OperationsProposal p = _proposals[i];
                hasher.Add(p.Number).Add(p.Sector.Front.Sector.Id).Add((int)p.Measure).Add(p.Arg).Add(p.Text).Add(p.Reason).Add(p.RaisedAt).Add((int)p.Status).Add(p.ResolvedAt).Add(p.Result);
            }

            hasher.Add(_journal.Count);
            for (int i = 0; i < _journal.Count; i++) hasher.Add(_journal[i].Minute).Add((int)_journal[i].Kind).Add(_journal[i].Text);
            hasher.Add(_reports.Count);
            for (int i = 0; i < _reports.Count; i++)
            {
                OperationsReport r = _reports[i];
                hasher.Add(r.Day).Add(r.Minute).Add(r.Immediate).Add((int)r.Assessment).Add(r.Index).Add(r.Previous).Add(r.Fired).Add(r.Boxes).Add(r.Contacts).Add(r.Close).Add(r.Infected)
                    .Add(r.Killed).Add(r.Wounded).Add(r.Alerts).Add(r.Falls).Add(r.Measures).Add(r.Proposals).Add(r.Open).Add(r.Worst).Add(r.Text).Add(r.Rows.Count);
                for (int k = 0; k < r.Rows.Count; k++)
                {
                    OperationsReportRow w = r.Rows[k];
                    hasher.Add(w.Callsign).Add((int)w.Status).Add(w.Minutes[0]).Add(w.Minutes[1]).Add(w.Minutes[2]).Add(w.Minutes[3]).Add(w.MeanTension).Add(w.MaxTension).Add(w.Fired)
                        .Add(w.Contacts).Add(w.Close).Add(w.Infected).Add(w.Killed).Add(w.Wounded).Add(w.Alerts);
                }
            }
        }
    }
}
