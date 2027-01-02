using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Text;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Combat.Recovery
{
    /// <summary>Fase de una operación de recaptura (0.0.47).</summary>
    public enum RecapturePhase : byte
    {
        /// <summary>Alistamiento de la fuerza en Base Central.</summary>
        Staging = 0,

        /// <summary>Marcha hacia la base de partida del sector.</summary>
        March = 1,

        /// <summary>Asalto en el interior del sector.</summary>
        Assault = 2,
    }

    /// <summary>Resultado de una operación de recaptura (0.0.47).</summary>
    public enum RecaptureOutcome : byte
    {
        Recaptured = 0,
        Repulsed = 1,
        Cancelled = 2,
    }

    /// <summary>
    /// Ocupación de un sector caído (0.0.47): infectados en su interior, que crecen cada hora mientras
    /// nadie lo disputa, y la consolidación del interior tras la recaptura.
    /// </summary>
    public sealed class SectorInfestation
    {
        internal SectorInfestation(FrontSector front)
        {
            Front = front;
        }

        public FrontSector Front { get; }

        public string Callsign => Front.Callsign;

        /// <summary>El sector está caído y ocupado.</summary>
        public bool Active { get; internal set; }

        /// <summary>Infectados en el interior del sector.</summary>
        public double Infected { get; internal set; }

        /// <summary>Máximo de infectados en el sector desde la caída.</summary>
        public double Peak { get; internal set; }

        /// <summary>Minuto en que empezó la ocupación (−1 sin ocupación).</summary>
        public long Since { get; internal set; } = -1;

        /// <summary>Infectados que entran por hora al ritmo del último minuto (se recalcula; no se guarda).</summary>
        public double Rate { get; internal set; }

        /// <summary>Tope de la infestación del sector.</summary>
        public double Cap { get; internal set; }

        /// <summary>Minuto en que termina la consolidación del interior tras la recaptura (−1 sin consolidación).</summary>
        public long ConsolidateUntil { get; internal set; } = -1;

        /// <summary>Puntos de control por hora de la consolidación en curso.</summary>
        public double ConsolidateRate { get; internal set; }

        /// <summary>Puntos de control ganados en la última consolidación.</summary>
        public double Consolidated { get; internal set; }

        /// <summary>Asaltos rechazados desde la caída.</summary>
        public int Repulses { get; internal set; }

        public bool Consolidating(long minute) => ConsolidateUntil > minute;
    }

    /// <summary>Operación de recaptura en curso (0.0.47): la fuerza, su fase y la relación de fuerzas.</summary>
    public sealed class RecaptureOperation
    {
        internal RecaptureOperation(int id, FrontSector sector, RecoveryPlanDefinition plan)
        {
            Id = id;
            Sector = sector;
            Plan = plan;
        }

        public int Id { get; }

        public FrontSector Sector { get; }

        public RecoveryPlanDefinition Plan { get; }

        internal readonly List<Squad> SquadList = new List<Squad>();

        public IReadOnlyList<Squad> Squads => SquadList;

        public RecapturePhase Phase { get; internal set; }

        /// <summary>Minutos que quedan de la fase.</summary>
        public double Remaining { get; internal set; }

        /// <summary>Minuto de la orden.</summary>
        public long OrderedAt { get; internal set; }

        /// <summary>Hombres de la fuerza al ordenarla.</summary>
        public int Men { get; internal set; }

        /// <summary>Potencia de asalto: la estimada al ordenar y la real al empezar el asalto.</summary>
        public double Power { get; internal set; }

        /// <summary>Infectados en el sector al empezar el asalto (0 antes).</summary>
        public double Engaged { get; internal set; }

        /// <summary>Relación de fuerzas al empezar el asalto (la estimada antes).</summary>
        public double Ratio { get; internal set; }

        /// <summary>Probabilidad de éxito al empezar el asalto (la estimada antes).</summary>
        public double Chance { get; internal set; }

        public string Callsign => Sector.Callsign;
    }

    /// <summary>Asiento de una operación de recaptura terminada (0.0.47).</summary>
    public sealed class RecaptureRecord
    {
        internal RecaptureRecord(string sector, string plan, RecaptureOutcome outcome, long ordered, long resolved, int squads, int men, double ratio, double chance,
            int killed, int evacuated, int wounded, double cleared, double left)
        {
            Sector = sector;
            Plan = plan;
            Outcome = outcome;
            Ordered = ordered;
            Resolved = resolved;
            Squads = squads;
            Men = men;
            Ratio = ratio;
            Chance = chance;
            Killed = killed;
            Evacuated = evacuated;
            Wounded = wounded;
            Cleared = cleared;
            Left = left;
        }

        /// <summary>Indicativo del sector.</summary>
        public string Sector { get; }

        /// <summary>Nombre del plan.</summary>
        public string Plan { get; }

        public RecaptureOutcome Outcome { get; }

        public long Ordered { get; }

        public long Resolved { get; }

        public int Squads { get; }

        public int Men { get; }

        public double Ratio { get; }

        public double Chance { get; }

        public int Killed { get; }

        public int Evacuated { get; }

        public int Wounded { get; }

        /// <summary>Infectados batidos.</summary>
        public double Cleared { get; }

        /// <summary>Infectados que quedan en el sector.</summary>
        public double Left { get; }
    }

    /// <summary>
    /// Caída y recuperación de los sectores (0.0.47). Un sector caído se infesta: al caer lo ocupan
    /// los infectados de <see cref="SectorStatusDefinition.InfestStart"/> por su nivel de amenaza, y
    /// cada hora entran más según la amenaza de campaña, la fase de la amenaza y la del día, hasta el
    /// tope. Para recuperarlo se ordena una operación de recaptura con un plan de recovery.json: la
    /// fuerza se forma con hombres de la reserva y material de Base Central, se alista, marcha y
    /// asalta; con éxito el sector vuelve en rojo con la fuerza de guarnición, el puesto reabierto y el
    /// interior en consolidación; si se rechaza, la fuerza se repliega y la infestación baja en parte.
    /// </summary>
    public sealed class RecoveryState : ISaveParticipant, IStateHashContributor
    {
        public const string Callsign = "MANDO DEL PERÍMETRO";

        public const string RandomStream = "cmb.recovery";

        /// <summary>Asientos de operaciones terminadas que se conservan.</summary>
        public const int HistoryCap = 12;

        /// <summary>Experiencia de cada superviviente del asalto.</summary>
        public const double AssaultGain = 3;

        private readonly List<SectorInfestation> _sectors = new List<SectorInfestation>();
        private readonly List<RecaptureOperation> _operations = new List<RecaptureOperation>();
        private readonly List<RecaptureRecord> _history = new List<RecaptureRecord>();

        public RecoveryState(GameCatalog catalog, PerimeterState perimeter, GarrisonState garrison, SectorIntegrityState integrity)
        {
            Catalog = catalog;
            Perimeter = perimeter;
            Garrison = garrison;
            Integrity = integrity;
            if (perimeter == null) return;
            for (int i = 0; i < perimeter.Sectors.Count; i++) _sectors.Add(new SectorInfestation(perimeter.Sectors[i]));
        }

        public GameCatalog Catalog { get; }

        public PerimeterState Perimeter { get; }

        public GarrisonState Garrison { get; }

        public SectorIntegrityState Integrity { get; }

        /// <summary>Amenaza de los sectores (la enlaza el sistema; no se guarda).</summary>
        internal ThreatState Threat { get; set; }

        public bool Configured => Catalog != null && Catalog.RecoveryPlans.Count > 0 && Catalog.StatusOf(SectorStatus.Fallen) != null && Garrison != null && Integrity != null;

        public IReadOnlyList<SectorInfestation> Sectors => _sectors;

        public IReadOnlyList<RecaptureOperation> Operations => _operations;

        /// <summary>Operaciones terminadas, de la más antigua a la más reciente.</summary>
        public IReadOnlyList<RecaptureRecord> History => _history;

        public int NextOperationId { get; internal set; } = 1;

        public int TotalOrdered { get; internal set; }

        public int TotalRecaptured { get; internal set; }

        public int TotalRepulsed { get; internal set; }

        public int TotalCancelled { get; internal set; }

        public int TotalKilled { get; internal set; }

        public int TotalEvacuated { get; internal set; }

        public int TotalWounded { get; internal set; }

        public double TotalCleared { get; internal set; }

        public int Revision { get; private set; }

        public void Touch() => Revision++;

        public SectorInfestation Of(FrontSector s) => s != null && s.Index >= 0 && s.Index < _sectors.Count ? _sectors[s.Index] : null;

        public RecaptureOperation OperationIn(FrontSector s)
        {
            for (int i = 0; i < _operations.Count; i++) if (_operations[i].Sector == s) return _operations[i];
            return null;
        }

        public RecaptureOperation FindOperation(int id)
        {
            for (int i = 0; i < _operations.Count; i++) if (_operations[i].Id == id) return _operations[i];
            return null;
        }

        public SectorStatusDefinition Fallen => Catalog.StatusOf(SectorStatus.Fallen);

        // ---------------------------------------------------------------- Infestación

        /// <summary>Infectados que ocupan el sector al caer.</summary>
        public double StartOf(FrontSector s) => Fallen.InfestStart * s.Sector.ThreatLevel;

        /// <summary>Tope de la infestación del sector.</summary>
        public double CapOf(FrontSector s) => Fallen.InfestCap * s.Sector.ThreatLevel;

        /// <summary>Infectados por hora que entran en el sector caído con la amenaza y la fase del día dadas.</summary>
        public double RateOf(FrontSector s, double threat, DayPhase phase)
        {
            double stage = Threat != null ? Threat.SectorFactor(s) : 1;
            return Fallen.InfestPerHour * s.Sector.ThreatLevel * Math.Max(0, threat) * PerimeterSystem.PhaseFactor(phase) * stage;
        }

        /// <summary>Infectados previstos al cabo de <paramref name="minutes"/> al ritmo vigente.</summary>
        public double Projected(SectorInfestation inf, double minutes)
        {
            if (inf == null || !inf.Active) return 0;
            return Math.Min(Math.Max(inf.Cap, inf.Infected), inf.Infected + inf.Rate * Math.Max(0, minutes) / 60.0);
        }

        // ---------------------------------------------------------------- Relación de fuerzas

        /// <summary>Potencia de asalto de una escuadra: hombres aptos × veteranía × (fuego + fuego contra masas).</summary>
        public static double PowerOf(Squad q)
        {
            if (q == null || q.Present <= 0) return 0;
            return q.Present * q.VeteranFactor * (q.Definition.Firepower + q.Definition.MassFire);
        }

        /// <summary>Potencia estimada de una escuadra tipo con hombres de la veteranía media <paramref name="veteran"/>.</summary>
        public static double PowerOf(SquadDefinition d, double veteran)
        {
            return d.Men * veteran * (d.Firepower + d.MassFire);
        }

        /// <summary>Relación de fuerzas: infectados que bate la fuerza entre los que ocupan el sector.</summary>
        public static double RatioOf(double power, RecoveryPlanDefinition plan, double infected)
        {
            return power * plan.Power / Math.Max(1, infected);
        }

        /// <summary>
        /// Probabilidad de éxito: la de que R × F ≥ 1 con la fortuna del combate F repartida por igual
        /// en 1 ± dispersión, es decir (1 + d − 1 / R) / 2d entre 0 y 1.
        /// </summary>
        public static double ChanceOf(double ratio, RecoveryPlanDefinition plan)
        {
            if (ratio <= 1e-9) return 0;
            double d = plan.Spread;
            return Math.Max(0, Math.Min(1, (1 + d - 1 / ratio) / (2 * d)));
        }

        /// <summary>Factor de las bajas por la relación de fuerzas: 1 con R = 1, menos con más fuerza (de 0.5 a 2).</summary>
        public static double LossFactor(double ratio) => Math.Max(0.5, Math.Min(2, 1.5 / (0.5 + Math.Max(0, ratio))));

        /// <summary>Relación de fuerzas que da la probabilidad <paramref name="chance"/>: 1 / (1 + d − 2d·p).</summary>
        public static double RatioFor(double chance, RecoveryPlanDefinition plan)
        {
            double d = plan.Spread;
            chance = Math.Max(0, Math.Min(1, chance));
            return 1 / (1 + d - 2 * d * chance);
        }

        /// <summary>Potencia de asalto que da la probabilidad <paramref name="chance"/> contra <paramref name="infected"/> infectados.</summary>
        public static double PowerFor(double chance, RecoveryPlanDefinition plan, double infected)
        {
            return RatioFor(chance, plan) * Math.Max(1, infected) / plan.Power;
        }

        /// <summary>Minutos desde la orden hasta el asalto: alistamiento y marcha.</summary>
        public static double LeadMinutes(RecoveryPlanDefinition plan, FrontSector s) => plan.PrepHours * 60 + GarrisonState.TransitMinutes(s);

        public static string Ratio(double r) => r.ToString("0.0", CultureInfo.InvariantCulture);

        /// <summary>El mismo texto que <see cref="Ratio"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.94).</summary>
        public static TextComposer AddRatio(TextComposer into, double r)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            return into.Add(r, "0.0");
        }

        public static string Count(double v) => Math.Round(Math.Max(0, v)).ToString("0", CultureInfo.InvariantCulture);

        /// <summary>El mismo texto que <see cref="Count"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.94).</summary>
        public static TextComposer AddCount(TextComposer into, double v) => into.Add(Math.Round(Math.Max(0, v)), "0");

        public static string PhaseText(RecapturePhase phase)
        {
            switch (phase)
            {
                case RecapturePhase.Staging: return "ALISTAMIENTO EN BASE CENTRAL";
                case RecapturePhase.March: return "MARCHA A LA BASE DE PARTIDA";
                default: return "ASALTO EN CURSO";
            }
        }

        public static string OutcomeText(RecaptureOutcome outcome)
        {
            switch (outcome)
            {
                case RecaptureOutcome.Recaptured: return "SECTOR RECUPERADO";
                case RecaptureOutcome.Repulsed: return "ASALTO RECHAZADO";
                default: return "OPERACIÓN SUSPENDIDA";
            }
        }

        // ---------------------------------------------------------------- Partes

        /// <summary>
        /// "SECTORES CAÍDOS: PN, 118 INFECTADOS, RECAPTURA EN MARCHA (ASALTO INMEDIATO, ASALTO EN 25 MIN)"
        /// (vacío si no hay ninguno caído ni en consolidación).
        /// </summary>
        public string SitrepClause()
        {
            System.Text.StringBuilder sb = null;
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorInfestation inf = _sectors[i];
                if (!inf.Active) continue;
                if (sb == null) sb = new System.Text.StringBuilder("SECTORES CAÍDOS: ");
                else sb.Append(" · ");
                sb.Append(inf.Callsign).Append(", ").Append(Count(inf.Infected)).Append(" INFECTADOS");
                RecaptureOperation op = OperationIn(inf.Front);
                if (op == null) sb.Append(", SIN OPERACIÓN DE RECAPTURA");
                else sb.Append(", RECAPTURA EN CURSO (").Append(op.Plan.Name).Append(", ").Append(PhaseText(op.Phase)).Append(')');
            }

            long minute = Perimeter != null ? Perimeter.Minute : 0;
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorInfestation inf = _sectors[i];
                if (!inf.Consolidating(minute)) continue;
                if (sb == null) sb = new System.Text.StringBuilder();
                else sb.Append(". ");
                sb.Append(inf.Callsign).Append(" RECUPERADO, EN CONSOLIDACIÓN ").Append(GarrisonState.Minutes(inf.ConsolidateUntil - minute));
            }

            return sb != null ? sb.ToString() : string.Empty;
        }

        // ---------------------------------------------------------------- Operaciones

        internal RecaptureOperation Open(FrontSector s, RecoveryPlanDefinition plan, long minute)
        {
            var op = new RecaptureOperation(NextOperationId++, s, plan) { Phase = RecapturePhase.Staging, Remaining = Math.Max(1, plan.PrepHours * 60), OrderedAt = minute };
            _operations.Add(op);
            TotalOrdered++;
            Touch();
            return op;
        }

        internal void Close(RecaptureOperation op, RecaptureOutcome outcome, long minute, int killed, int evacuated, int wounded, double cleared, double left)
        {
            _operations.Remove(op);
            _history.Add(new RecaptureRecord(op.Callsign, op.Plan.Name, outcome, op.OrderedAt, minute, op.SquadList.Count, op.Men, op.Ratio, op.Chance, killed, evacuated, wounded, cleared, left));
            if (_history.Count > HistoryCap) _history.RemoveAt(0);
            switch (outcome)
            {
                case RecaptureOutcome.Recaptured:
                    TotalRecaptured++;
                    break;
                case RecaptureOutcome.Repulsed:
                    TotalRepulsed++;
                    break;
                default:
                    TotalCancelled++;
                    break;
            }

            TotalKilled += killed;
            TotalEvacuated += evacuated;
            TotalWounded += wounded;
            TotalCleared += cleared;
            Touch();
        }

        // ---------------------------------------------------------------- Persistencia

        public string SaveKey => "cmb.recovery";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("next", NextOperationId);
            if (TotalOrdered > 0)
            {
                root.Set("ordered", TotalOrdered).Set("won", TotalRecaptured).Set("repulsed", TotalRepulsed).Set("cancelled", TotalCancelled).Set("killed", TotalKilled)
                    .Set("evacuated", TotalEvacuated).Set("wounded", TotalWounded).Set("cleared", TotalCleared);
            }

            var sectors = new JsonArray();
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorInfestation inf = _sectors[i];
                if (!inf.Active && inf.ConsolidateUntil < 0 && inf.Repulses == 0) continue;
                var o = new JsonObject().Set("sector", inf.Front.Sector.Id);
                if (inf.Active) o.Set("infected", inf.Infected).Set("peak", inf.Peak).Set("since", inf.Since);
                if (inf.ConsolidateUntil >= 0) o.Set("until", inf.ConsolidateUntil).Set("rate", inf.ConsolidateRate).Set("gained", inf.Consolidated);
                if (inf.Repulses > 0) o.Set("repulses", inf.Repulses);
                sectors.Add(o);
            }

            root.Set("sectors", sectors);
            var ops = new JsonArray();
            for (int i = 0; i < _operations.Count; i++)
            {
                RecaptureOperation op = _operations[i];
                var squads = new JsonArray();
                for (int k = 0; k < op.SquadList.Count; k++) squads.Add(op.SquadList[k].Id);
                ops.Add(new JsonObject().Set("id", op.Id).Set("sector", op.Sector.Sector.Id).Set("plan", op.Plan.Id).Set("phase", (int)op.Phase).Set("remaining", op.Remaining)
                    .Set("ordered", op.OrderedAt).Set("men", op.Men).Set("power", op.Power).Set("engaged", op.Engaged).Set("ratio", op.Ratio).Set("chance", op.Chance).Set("squads", squads));
            }

            root.Set("operations", ops);
            var history = new JsonArray();
            for (int i = 0; i < _history.Count; i++)
            {
                RecaptureRecord r = _history[i];
                history.Add(new JsonObject().Set("s", r.Sector).Set("p", r.Plan).Set("o", (int)r.Outcome).Set("a", r.Ordered).Set("b", r.Resolved).Set("q", r.Squads).Set("m", r.Men)
                    .Set("r", r.Ratio).Set("c", r.Chance).Set("k", r.Killed).Set("e", r.Evacuated).Set("w", r.Wounded).Set("x", r.Cleared).Set("l", r.Left));
            }

            root.Set("history", history);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            NextOperationId = Math.Max(1, state.GetInt("next", 1));
            TotalOrdered = Math.Max(0, state.GetInt("ordered", 0));
            TotalRecaptured = Math.Max(0, state.GetInt("won", 0));
            TotalRepulsed = Math.Max(0, state.GetInt("repulsed", 0));
            TotalCancelled = Math.Max(0, state.GetInt("cancelled", 0));
            TotalKilled = Math.Max(0, state.GetInt("killed", 0));
            TotalEvacuated = Math.Max(0, state.GetInt("evacuated", 0));
            TotalWounded = Math.Max(0, state.GetInt("wounded", 0));
            TotalCleared = Math.Max(0, state.GetDouble("cleared", 0));
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorInfestation inf = _sectors[i];
                inf.Active = false;
                inf.Infected = inf.Peak = inf.Rate = inf.Consolidated = inf.ConsolidateRate = 0;
                inf.Since = inf.ConsolidateUntil = -1;
                inf.Repulses = 0;
                inf.Cap = Configured ? CapOf(inf.Front) : 0;
            }

            JsonArray sectors = state.GetArray("sectors", true);
            for (int i = 0; i < sectors.Count; i++)
            {
                JsonObject o = sectors[i].AsObject();
                FrontSector f = Perimeter != null ? Perimeter.Find(o.GetString("sector", string.Empty)) : null;
                SectorInfestation inf = Of(f);
                if (inf == null)
                {
                    context?.Warn("SECTOR DESCARTADO AL CARGAR LA RECAPTURA: " + o.GetString("sector", string.Empty));
                    continue;
                }

                inf.Infected = Math.Max(0, o.GetDouble("infected", 0));
                inf.Peak = Math.Max(inf.Infected, o.GetDouble("peak", 0));
                inf.Since = Math.Max(-1, o.GetLong("since", -1));
                inf.Active = inf.Since >= 0 && f.Fallen;
                inf.ConsolidateUntil = Math.Max(-1, o.GetLong("until", -1));
                inf.ConsolidateRate = Math.Max(0, o.GetDouble("rate", 0));
                inf.Consolidated = Math.Max(0, o.GetDouble("gained", 0));
                inf.Repulses = Math.Max(0, o.GetInt("repulses", 0));
            }

            _operations.Clear();
            JsonArray ops = state.GetArray("operations", true);
            for (int i = 0; i < ops.Count; i++)
            {
                JsonObject o = ops[i].AsObject();
                FrontSector f = Perimeter != null ? Perimeter.Find(o.GetString("sector", string.Empty)) : null;
                RecoveryPlanDefinition plan;
                int id = o.GetInt("id", 0);
                if (f == null || Catalog == null || !Catalog.RecoveryPlans.TryGet(o.GetString("plan", string.Empty), out plan) || id <= 0 || FindOperation(id) != null || OperationIn(f) != null)
                {
                    context?.Warn("OPERACIÓN DE RECAPTURA DESCARTADA AL CARGAR: " + o.GetString("sector", string.Empty));
                    continue;
                }

                int phase = Math.Max(0, Math.Min((int)RecapturePhase.Assault, o.GetInt("phase", 0)));
                var op = new RecaptureOperation(id, f, plan)
                {
                    Phase = (RecapturePhase)phase,
                    Remaining = Math.Max(0, o.GetDouble("remaining", 0)),
                    OrderedAt = Math.Max(0, o.GetLong("ordered", 0)),
                    Men = Math.Max(0, o.GetInt("men", 0)),
                    Power = Math.Max(0, o.GetDouble("power", 0)),
                    Engaged = Math.Max(0, o.GetDouble("engaged", 0)),
                    Ratio = Math.Max(0, o.GetDouble("ratio", 0)),
                    Chance = Math.Max(0, Math.Min(1, o.GetDouble("chance", 0))),
                };
                JsonArray squads = o.GetArray("squads", true);
                for (int k = 0; k < squads.Count; k++)
                {
                    Squad q = Garrison != null ? Garrison.Find(squads[k].AsInt()) : null;
                    if (q != null && q.Operation == id && q.Sector == f) op.SquadList.Add(q);
                }

                NextOperationId = Math.Max(NextOperationId, id + 1);
                _operations.Add(op);
            }

            _history.Clear();
            JsonArray history = state.GetArray("history", true);
            for (int i = 0; i < history.Count; i++)
            {
                JsonObject o = history[i].AsObject();
                int outcome = Math.Max(0, Math.Min((int)RecaptureOutcome.Cancelled, o.GetInt("o", 0)));
                _history.Add(new RecaptureRecord(o.GetString("s", string.Empty), o.GetString("p", string.Empty), (RecaptureOutcome)outcome, o.GetLong("a", 0), o.GetLong("b", 0),
                    o.GetInt("q", 0), o.GetInt("m", 0), o.GetDouble("r", 0), o.GetDouble("c", 0), o.GetInt("k", 0), o.GetInt("e", 0), o.GetInt("w", 0), o.GetDouble("x", 0), o.GetDouble("l", 0)));
            }

            while (_history.Count > HistoryCap) _history.RemoveAt(0);
            Touch();
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(NextOperationId).Add(TotalOrdered).Add(TotalRecaptured).Add(TotalRepulsed).Add(TotalCancelled).Add(TotalKilled).Add(TotalEvacuated).Add(TotalWounded).Add(TotalCleared)
                .Add(_sectors.Count).Add(_operations.Count).Add(_history.Count);
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorInfestation inf = _sectors[i];
                hasher.Add(inf.Active).Add(inf.Infected).Add(inf.Peak).Add(inf.Since).Add(inf.ConsolidateUntil).Add(inf.ConsolidateRate).Add(inf.Consolidated).Add(inf.Repulses);
            }

            for (int i = 0; i < _operations.Count; i++)
            {
                RecaptureOperation op = _operations[i];
                hasher.Add(op.Id).Add(op.Sector.Sector.Id).Add(op.Plan.Id).Add((int)op.Phase).Add(op.Remaining).Add(op.OrderedAt).Add(op.Men).Add(op.Power).Add(op.Engaged).Add(op.Ratio)
                    .Add(op.Chance).Add(op.SquadList.Count);
                for (int k = 0; k < op.SquadList.Count; k++) hasher.Add(op.SquadList[k].Id);
            }

            for (int i = 0; i < _history.Count; i++)
            {
                RecaptureRecord r = _history[i];
                hasher.Add(r.Sector).Add(r.Plan).Add((int)r.Outcome).Add(r.Ordered).Add(r.Resolved).Add(r.Killed).Add(r.Evacuated).Add(r.Wounded).Add(r.Cleared).Add(r.Left);
            }
        }
    }
}
