using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Logistics.Works
{
    public enum RoadWorkStatus
    {
        /// <summary>En el catálogo, sin ordenar.</summary>
        Planned = 0,

        /// <summary>Ordenada y pagada: en la cola de obras.</summary>
        Ordered = 1,

        /// <summary>Terminada: su efecto está aplicado a la ruta.</summary>
        Done = 2,
    }

    /// <summary>Por qué una obra ordenada no avanza en este minuto.</summary>
    public enum RoadWorkHold
    {
        /// <summary>Una sección de zapadores trabaja en ella.</summary>
        None = 0,

        /// <summary>Todas las secciones despejan bloqueos o trabajan en obras anteriores de la cola.</summary>
        NoSection = 1,

        /// <summary>Repliegue tras un ataque contra la obra.</summary>
        Halted = 2,

        /// <summary>La ruta en obras está bloqueada: primero hay que despejarla.</summary>
        RouteBlocked = 3,
    }

    public static class RoadWorkHolds
    {
        public static string Label(RoadWorkHold hold)
        {
            switch (hold)
            {
                case RoadWorkHold.NoSection: return "EN ESPERA DE SECCIÓN DE ZAPADORES";
                case RoadWorkHold.Halted: return "REPLIEGUE TRAS ATAQUE";
                case RoadWorkHold.RouteBlocked: return "RUTA BLOQUEADA: PENDIENTE DE DESPEJE";
                default: return "SECCIÓN TRABAJANDO";
            }
        }
    }

    /// <summary>Obra de vías del catálogo con su estado en la campaña.</summary>
    public sealed class RoadWork
    {
        internal RoadWork(RoadWorkDefinition definition)
        {
            Definition = definition;
            Finding = -1;
            FinishedAt = -1;
        }

        public RoadWorkDefinition Definition { get; }

        public string Id => Definition.Id;

        public string Name => Definition.Name;

        public RoadWorkStatus Status { get; internal set; }

        /// <summary>Puesto en la cola (menor primero); solo con la obra ordenada.</summary>
        public int Sequence { get; internal set; }

        /// <summary>Minuto de obras en que se ordenó.</summary>
        public long OrderedAt { get; internal set; }

        /// <summary>Minutos de sección trabajados (reconocimiento incluido).</summary>
        public double Progress { get; internal set; }

        /// <summary>Minutos de obra añadidos por el obstáculo hallado en el reconocimiento.</summary>
        public double Extra { get; internal set; }

        /// <summary>Obstáculo hallado (índice en <see cref="RoadWorksState.Findings"/>; −1 ninguno).</summary>
        public int Finding { get; internal set; }

        /// <summary>Reconocimiento de la traza terminado.</summary>
        public bool ReconDone { get; internal set; }

        /// <summary>Minuto de obras hasta el que la sección se repliega tras un ataque.</summary>
        public long HaltedUntil { get; internal set; }

        /// <summary>Ataques sufridos por la obra.</summary>
        public int Attacks { get; internal set; }

        /// <summary>Minutos de trabajo perdidos por ataques.</summary>
        public double LostMinutes { get; internal set; }

        /// <summary>Una sección trabaja en la obra en este minuto.</summary>
        public bool Working { get; internal set; }

        public RoadWorkHold Hold { get; internal set; }

        /// <summary>Minuto de obras en que terminó (−1 si no ha terminado).</summary>
        public long FinishedAt { get; internal set; }

        public bool Ordered => Status == RoadWorkStatus.Ordered;

        public bool Done => Status == RoadWorkStatus.Done;

        public double ReconMinutes => Definition.ReconMinutes;

        public double TotalMinutes => Math.Max(1, Definition.ReconMinutes + Definition.BuildMinutes + Extra);

        public double RemainingMinutes => Math.Max(0, TotalMinutes - Progress);

        /// <summary>En fase de reconocimiento (aún sin terminarlo).</summary>
        public bool InRecon => !ReconDone && Definition.ReconMinutes > 0;

        /// <summary>Avance total [0, 1].</summary>
        public double Fraction => Done ? 1 : Status == RoadWorkStatus.Planned ? 0 : Math.Max(0, Math.Min(1, Progress / TotalMinutes));

        internal void Reset()
        {
            Status = RoadWorkStatus.Planned;
            Sequence = 0;
            OrderedAt = 0;
            Progress = 0;
            Extra = 0;
            Finding = -1;
            ReconDone = false;
            HaltedUntil = 0;
            Attacks = 0;
            LostMinutes = 0;
            Working = false;
            Hold = RoadWorkHold.None;
            FinishedAt = -1;
        }
    }

    /// <summary>
    /// Obras de vías (0.0.37): catálogo de obras con su estado, cola de obras ordenadas y
    /// estadística. Las secciones de zapadores que el centro de control de rutas no emplea en
    /// despejar bloqueos trabajan aquí, una por obra, por orden de cola.
    /// </summary>
    public sealed class RoadWorksState : ISaveParticipant, IStateHashContributor
    {
        public const string Unlock = "unl.roadworks";

        public const string Callsign = "OBRAS DE VÍAS";

        /// <summary>Intervalo de evaluación de ataques contra las obras (minutos).</summary>
        public const int EventMinutes = 10;

        /// <summary>Intervalo del PARTE DE OBRAS (minutos).</summary>
        public const int ReportMinutes = 360;

        /// <summary>Obras ordenadas a la vez como máximo.</summary>
        public const int MaxOrdered = 6;

        /// <summary>Probabilidad de ataque por evaluación a riesgo de referencia (0.05) y amenaza 1.</summary>
        public const double AttackChance = 0.004;

        /// <summary>Actividad hostil que deja en la ruta un ataque contra la obra.</summary>
        public const double AttackActivity = 0.2;

        public const double MinSetbackMinutes = 30;

        public const double MaxSetbackMinutes = 90;

        /// <summary>Repliegue de la sección tras un ataque.</summary>
        public const int HaltMinutes = 60;

        /// <summary>Probabilidad de hallar un obstáculo en el reconocimiento a exposición 1.</summary>
        public const double FindingChance = 0.35;

        /// <summary>Material devuelto al cancelar una obra ya empezada.</summary>
        public const double StartedRefund = 0.5;

        /// <summary>Obstáculos del reconocimiento y su recargo sobre las horas de obra.</summary>
        /// <summary>Hallazgo de vehículos calcinados en la traza (0.0.38: deja restos recuperables).</summary>
        public const int WreckFinding = 2;

        public static readonly string[] Findings =
        {
            "CAMPO DE MINAS EN LA TRAZA",
            "OBRA DE FÁBRICA DERRUIDA",
            "VEHÍCULOS CALCINADOS Y RESTOS EN LA CALZADA",
            "TALUD INESTABLE SOBRE LA TRAZA",
        };

        public static readonly double[] FindingSurcharge = { 0.25, 0.20, 0.15, 0.30 };

        private readonly List<RoadWork> _works = new List<RoadWork>();
        private readonly Dictionary<string, RoadWork> _byId = new Dictionary<string, RoadWork>(StringComparer.Ordinal);

        public RoadWorksState(GameCatalog catalog)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            Catalog = catalog;
            foreach (RoadWorkDefinition d in catalog.RoadWorks)
            {
                var w = new RoadWork(d);
                _works.Add(w);
                _byId[d.Id] = w;
            }
        }

        public GameCatalog Catalog { get; }

        public bool HasWorks => _works.Count > 0;

        public IReadOnlyList<RoadWork> Works => _works;

        public long Minute { get; internal set; }

        public bool Announced { get; internal set; }

        public int NextSequence { get; internal set; } = 1;

        public int TotalCompleted { get; internal set; }

        public int TotalOpened { get; internal set; }

        public int TotalAttacks { get; internal set; }

        public int TotalFindings { get; internal set; }

        public int TotalCanceled { get; internal set; }

        public double TotalLostMinutes { get; internal set; }

        public int PeriodAttacks { get; internal set; }

        public int PeriodCompleted { get; internal set; }

        public int Revision { get; private set; }

        internal void Touch() => Revision++;

        public RoadWork Find(string id)
        {
            RoadWork w;
            return id != null && _byId.TryGetValue(id, out w) ? w : null;
        }

        public RoadWork Find(RoadWorkDefinition definition) => definition != null ? Find(definition.Id) : null;

        public int OrderedCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _works.Count; i++)
                {
                    if (_works[i].Ordered) n++;
                }

                return n;
            }
        }

        public int WorkingCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _works.Count; i++)
                {
                    if (_works[i].Working) n++;
                }

                return n;
            }
        }

        /// <summary>Obras ordenadas por puesto en la cola (rellena <paramref name="buffer"/>).</summary>
        public List<RoadWork> Queue(List<RoadWork> buffer)
        {
            buffer.Clear();
            for (int i = 0; i < _works.Count; i++)
            {
                if (_works[i].Ordered) buffer.Add(_works[i]);
            }

            buffer.Sort((a, b) => a.Sequence != b.Sequence ? a.Sequence.CompareTo(b.Sequence) : a.Definition.Index.CompareTo(b.Definition.Index));
            return buffer;
        }

        /// <summary>Obras de una ruta (en orden del catálogo).</summary>
        public void OnRoute(RouteDefinition route, List<RoadWork> buffer)
        {
            buffer.Clear();
            for (int i = 0; i < _works.Count; i++)
            {
                if (_works[i].Definition.Route == route) buffer.Add(_works[i]);
            }
        }

        /// <summary>Puesto en la cola, desde 1 (0 si no está ordenada).</summary>
        public int PositionOf(RoadWork work)
        {
            if (work == null || !work.Ordered) return 0;
            int position = 1;
            for (int i = 0; i < _works.Count; i++)
            {
                RoadWork o = _works[i];
                if (o == work || !o.Ordered) continue;
                if (o.Sequence < work.Sequence || (o.Sequence == work.Sequence && o.Definition.Index < work.Definition.Index)) position++;
            }

            return position;
        }

        /// <summary>Rendimiento de una sección por fase del día (la noche obliga a trabajar a medias).</summary>
        public static double PhaseRate(DayPhase phase)
        {
            switch (phase)
            {
                case DayPhase.Dawn:
                case DayPhase.Dusk:
                    return 0.8;
                case DayPhase.Night:
                    return 0.5;
                default:
                    return 1.0;
            }
        }

        public string SaveKey => "log.roadworks";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("minute", Minute);
            root.Set("announced", Announced);
            root.Set("next", NextSequence);
            root.Set("completed", TotalCompleted);
            root.Set("opened", TotalOpened);
            root.Set("attacks", TotalAttacks);
            root.Set("findings", TotalFindings);
            root.Set("canceled", TotalCanceled);
            root.Set("lost", TotalLostMinutes);
            root.Set("periodAttacks", PeriodAttacks);
            root.Set("periodCompleted", PeriodCompleted);
            var works = new JsonArray();
            for (int i = 0; i < _works.Count; i++)
            {
                RoadWork w = _works[i];
                if (w.Status == RoadWorkStatus.Planned) continue;
                var o = new JsonObject();
                o.Set("id", w.Id);
                o.Set("status", (int)w.Status);
                o.Set("seq", w.Sequence);
                o.Set("at", w.OrderedAt);
                o.Set("progress", w.Progress);
                o.Set("extra", w.Extra);
                o.Set("finding", w.Finding);
                o.Set("recon", w.ReconDone);
                o.Set("halted", w.HaltedUntil);
                o.Set("attacks", w.Attacks);
                o.Set("lost", w.LostMinutes);
                o.Set("working", w.Working);
                o.Set("hold", (int)w.Hold);
                o.Set("finished", w.FinishedAt);
                works.Add(o);
            }

            root.Set("works", works);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            Minute = Math.Max(0, state.GetLong("minute", 0));
            Announced = state.GetBool("announced", Minute > 0);
            NextSequence = Math.Max(1, state.GetInt("next", 1));
            TotalCompleted = Math.Max(0, state.GetInt("completed", 0));
            TotalOpened = Math.Max(0, state.GetInt("opened", 0));
            TotalAttacks = Math.Max(0, state.GetInt("attacks", 0));
            TotalFindings = Math.Max(0, state.GetInt("findings", 0));
            TotalCanceled = Math.Max(0, state.GetInt("canceled", 0));
            TotalLostMinutes = Math.Max(0, Finite(state.GetDouble("lost", 0)));
            PeriodAttacks = Math.Max(0, state.GetInt("periodAttacks", 0));
            PeriodCompleted = Math.Max(0, state.GetInt("periodCompleted", 0));
            foreach (RoadWork w in _works) w.Reset();
            JsonArray works = state.GetArray("works", true);
            for (int i = 0; i < works.Count; i++)
            {
                JsonObject o = works[i].AsObject();
                RoadWork w = Find(o.GetString("id", string.Empty));
                if (w == null)
                {
                    context.Warn("OBRA DE VÍAS RETIRADA DEL CATÁLOGO DESCARTADA: " + o.GetString("id", "?"));
                    continue;
                }

                int status = o.GetInt("status", 0);
                if (status != (int)RoadWorkStatus.Ordered && status != (int)RoadWorkStatus.Done) continue;
                w.Status = (RoadWorkStatus)status;
                w.Sequence = o.GetInt("seq", 0);
                if (w.Sequence >= NextSequence) NextSequence = w.Sequence + 1;
                w.OrderedAt = Math.Max(0, Math.Min(Minute, o.GetLong("at", 0)));
                w.Attacks = Math.Max(0, o.GetInt("attacks", 0));
                w.LostMinutes = Math.Max(0, Finite(o.GetDouble("lost", 0)));
                if (w.Done)
                {
                    w.FinishedAt = Math.Max(0, Math.Min(Minute, o.GetLong("finished", Minute)));
                    w.ReconDone = true;
                    int doneFinding = o.GetInt("finding", -1);
                    w.Finding = doneFinding >= 0 && doneFinding < Findings.Length ? doneFinding : -1;
                    w.Extra = Math.Max(0, Finite(o.GetDouble("extra", 0)));
                    w.Progress = w.TotalMinutes;
                    // El último repliegue queda en la ficha de la obra terminada (y en la huella).
                    w.HaltedUntil = Math.Max(0, o.GetLong("halted", 0));
                    continue;
                }

                w.Extra = Math.Max(0, Math.Min(w.Definition.BuildMinutes, Finite(o.GetDouble("extra", 0))));
                int finding = o.GetInt("finding", -1);
                w.Finding = finding >= 0 && finding < Findings.Length ? finding : -1;
                w.ReconDone = o.GetBool("recon", false) || w.Definition.ReconMinutes <= 0;
                double progress = Math.Max(0, Finite(o.GetDouble("progress", 0)));
                // Una obra pendiente nunca llega a su total (se habría terminado ese mismo minuto).
                w.Progress = Math.Min(progress, Math.Max(0, w.TotalMinutes - 1e-6));
                if (!w.ReconDone) w.Progress = Math.Min(w.Progress, Math.Max(0, w.Definition.ReconMinutes - 1e-6));
                w.HaltedUntil = Math.Max(0, o.GetLong("halted", 0));
                w.Working = o.GetBool("working", false);
                int hold = o.GetInt("hold", (int)RoadWorkHold.NoSection);
                w.Hold = hold >= 0 && hold <= (int)RoadWorkHold.RouteBlocked ? (RoadWorkHold)hold : RoadWorkHold.NoSection;
            }

            Revision++;
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Minute).Add(Announced).Add(NextSequence).Add(TotalCompleted).Add(TotalOpened).Add(TotalAttacks).Add(TotalFindings).Add(TotalCanceled)
                .Add(TotalLostMinutes).Add(PeriodAttacks).Add(PeriodCompleted).Add(_works.Count);
            for (int i = 0; i < _works.Count; i++)
            {
                RoadWork w = _works[i];
                hasher.Add((int)w.Status).Add(w.Sequence).Add(w.OrderedAt).Add(w.Progress).Add(w.Extra).Add(w.Finding).Add(w.ReconDone).Add(w.HaltedUntil)
                    .Add(w.Attacks).Add(w.LostMinutes).Add(w.Working).Add((int)w.Hold).Add(w.FinishedAt);
            }
        }

        private static double Finite(double value) => double.IsNaN(value) || double.IsInfinity(value) ? 0 : value;
    }
}
