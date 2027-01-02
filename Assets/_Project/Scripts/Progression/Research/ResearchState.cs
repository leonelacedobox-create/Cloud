using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Stats;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;
using Retaguardia.Economy.Personnel;

namespace Retaguardia.Progression.Research
{
    /// <summary>Situación de un expediente de investigación (0.0.59).</summary>
    public enum ResearchStatus : byte
    {
        /// <summary>Le faltan expedientes previos por cerrar.</summary>
        Locked = 0,

        /// <summary>Requisitos cerrados; faltan pruebas de la campaña.</summary>
        Gathering = 1,

        /// <summary>Se puede abrir.</summary>
        Available = 2,

        /// <summary>Abierto y en cola, detrás del que está en estudio.</summary>
        Queued = 3,

        /// <summary>En estudio: la sección le dedica sus horas.</summary>
        Studying = 4,

        /// <summary>Cerrado: sus medidas están en vigor.</summary>
        Closed = 5,
    }

    /// <summary>Resultado de una orden a la Sección Técnica de Investigación (0.0.59).</summary>
    public enum ResearchResult : byte
    {
        Ok = 0,
        NotReady = 1,
        Unknown = 2,
        Closed = 3,
        AlreadyOpen = 4,
        QueueFull = 5,
        RequirementMissing = 6,
        EvidenceMissing = 7,
        InsufficientResources = 8,
        NotOpen = 9,
        Unchanged = 10,
    }

    /// <summary>Un expediente del catálogo y su avance en la campaña (0.0.59).</summary>
    public sealed class ResearchFile
    {
        internal ResearchFile(ResearchDefinition definition, ResearchDefinition branch, int index)
        {
            Definition = definition;
            Branch = branch;
            Index = index;
            Title = definition.Code + " " + definition.Name;
        }

        public ResearchDefinition Definition { get; }

        public ResearchDefinition Branch { get; }

        public int Index { get; }

        public string Id => Definition.Id;

        public string Code => Definition.Code;

        /// <summary>"INF-01 PATRONES DE ACTIVIDAD NOCTURNA" (0.0.96: se compone al crear el expediente; la signatura y el nombre no cambian).</summary>
        public string Title { get; }

        /// <summary>Horas de estudio acumuladas.</summary>
        public double Progress { get; internal set; }

        public double Remaining => Math.Max(0, Definition.Hours - Progress);

        public double Fraction => Definition.Hours > 0 ? Math.Max(0, Math.Min(1, Progress / Definition.Hours)) : 0;

        /// <summary>Abierto (en estudio o en cola) y pagado.</summary>
        public bool Open { get; internal set; }

        public bool Closed { get; internal set; }

        public long OpenedAt { get; internal set; } = -1;

        public long ClosedAt { get; internal set; } = -1;

        /// <summary>Ya se dio parte de que tiene sus pruebas reunidas.</summary>
        public bool Announced { get; internal set; }

        public override string ToString() => Code;
    }

    /// <summary>Parte diario de la Sección Técnica de Investigación.</summary>
    public sealed class ResearchReport
    {
        public long Day { get; internal set; }

        public long Minute { get; internal set; }

        /// <summary>Horas de estudio por hora en el momento del parte.</summary>
        public double Rate { get; internal set; }

        /// <summary>Horas de estudio de las últimas 24 h.</summary>
        public double Studied { get; internal set; }

        /// <summary>Expedientes cerrados en las últimas 24 h.</summary>
        public int Closed { get; internal set; }

        public string Text { get; internal set; } = string.Empty;
    }

    /// <summary>Asiento del diario de la sección: aperturas, cierres, anulaciones y prioridades.</summary>
    public sealed class ResearchEntry
    {
        public long Minute { get; internal set; }

        public string Text { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// Sección Técnica de Investigación (0.0.59, guardado <c>prog.research</c>). Lleva los expedientes del
    /// catálogo, la cola de estudio (el primero es el que está en estudio), el ritmo de la sección
    /// (analistas × horas por analista × velocidad de estudio × aprendizaje por la moral de la retaguardia),
    /// las pruebas que da cada contador de la campaña y las medidas de los expedientes cerrados, que aplica
    /// como fuentes de modificadores <c>rsc:&lt;id&gt;</c>. Las fuentes no se guardan: se rehacen al cargar.
    /// </summary>
    public sealed class ResearchState : IStateHashContributor, ISaveParticipant
    {
        public const string Callsign = "SECCIÓN TÉCNICA";

        public const string SourcePrefix = "rsc:";

        public const int MaxReports = 7;

        public const int MaxJournal = 16;

        private readonly List<ResearchFile> _files = new List<ResearchFile>();
        private readonly List<ResearchFile> _queue = new List<ResearchFile>();
        private readonly Dictionary<string, ResearchFile> _byId = new Dictionary<string, ResearchFile>(StringComparer.Ordinal);
        private readonly List<ResearchReport> _reports = new List<ResearchReport>();
        private readonly List<ResearchEntry> _journal = new List<ResearchEntry>();
        private readonly ModifierRegistry _modifiers;
        private readonly CampaignCounters _counters;

        public ResearchState(GameCatalog catalog, EconomyState economy, ModifierRegistry modifiers, CampaignCounters counters)
        {
            Catalog = Guard.NotNull(catalog, nameof(catalog));
            Economy = economy;
            _modifiers = modifiers;
            _counters = counters;
            Configured = catalog.HasResearch && economy != null;
            if (!Configured) return;
            Office = catalog.ResearchOffice;
            for (int i = 0; i < catalog.ResearchFiles.Count; i++)
            {
                ResearchDefinition d = catalog.ResearchFiles[i];
                ResearchDefinition branch;
                catalog.Research.TryGet(d.Branch, out branch);
                var f = new ResearchFile(d, branch, _files.Count);
                _files.Add(f);
                _byId[d.Id] = f;
            }
        }

        public GameCatalog Catalog { get; }

        public EconomyState Economy { get; }

        public bool Configured { get; }

        public ResearchDefinition Office { get; }

        /// <summary>Personal de retaguardia: su moral acelera o frena el estudio (lo fija el sistema).</summary>
        public RearPersonnelState Rear { get; internal set; }

        public IReadOnlyList<ResearchFile> Files => _files;

        public IReadOnlyList<ResearchDefinition> Branches => Catalog.ResearchBranches;

        /// <summary>Cola de estudio: el primero está en estudio.</summary>
        public IReadOnlyList<ResearchFile> Queue => _queue;

        public ResearchFile Studying => _queue.Count > 0 ? _queue[0] : null;

        public IReadOnlyList<ResearchReport> Reports => _reports;

        public IReadOnlyList<ResearchEntry> Journal => _journal;

        public bool Started { get; internal set; }

        public long Now { get; internal set; } = -1;

        public int Revision { get; private set; }

        public int TotalOpened { get; internal set; }

        public int TotalClosed { get; internal set; }

        public int TotalCancelled { get; internal set; }

        public double TotalStudied { get; internal set; }

        /// <summary>Horas de estudio perdidas con la cola vacía.</summary>
        public double IdleHours { get; internal set; }

        public double DayStudied { get; internal set; }

        public int DayClosed { get; internal set; }

        /// <summary>Expedientes en cola, sin contar el que está en estudio, que admite la sección.</summary>
        public int QueueCapacity => Configured ? Office.Queue + 1 : 0;

        internal void Touch() => Revision++;

        // ---------------------------------------------------------------- Ritmo

        /// <summary>Analistas: plantilla más las salas de análisis, hasta el tope.</summary>
        public int Analysts
        {
            get
            {
                if (!Configured) return 0;
                double extra = _modifiers != null ? _modifiers.Apply(StatKeys.ResearchAnalysts, 0) : 0;
                return Math.Max(0, Math.Min(Office.MaxAnalysts, Office.Analysts + (int)Math.Floor(extra + 1e-9)));
            }
        }

        /// <summary>Velocidad de estudio (doctrina y mejoras).</summary>
        public double Speed => _modifiers != null ? Math.Max(0, _modifiers.Factor(StatKeys.ResearchSpeed)) : 1;

        /// <summary>Aprendizaje por la moral de la retaguardia.</summary>
        public double Learning => Rear != null && Rear.Configured ? Rear.MoraleLearning : 1;

        /// <summary>Horas de estudio por hora.</summary>
        public double Rate => Configured ? Analysts * Office.HoursPerAnalyst * Speed * Learning : 0;

        // ---------------------------------------------------------------- Consultas

        public ResearchFile Find(string id)
        {
            ResearchFile f;
            return id != null && _byId.TryGetValue(id, out f) ? f : null;
        }

        public double Evidence(ResearchFile f) => f.Definition.Evidence != null && _counters != null ? _counters.Get(f.Definition.Evidence.Counter) : 0;

        /// <summary>
        /// Las pruebas reunidas, como mucho la cifra pedida (0.0.96; el tope no baja de 1e-9, el divisor de la barra del
        /// panel). Lo que se muestra y si alcanzan salen igual que de <see cref="Evidence"/>, y una lectura abierta no
        /// cuenta lo que sigue subiendo el contador una vez reunidas.
        /// </summary>
        public double EvidenceUpTo(ResearchFile f) =>
            f.Definition.Evidence != null && _counters != null ? _counters.UpTo(f.Definition.Evidence.Counter, Math.Max(f.Definition.Evidence.Amount, 1e-9)) : 0;

        public bool EvidenceMet(ResearchFile f) => f.Definition.Evidence == null || EvidenceUpTo(f) + 1e-9 >= f.Definition.Evidence.Amount;

        public bool RequirementsMet(ResearchFile f)
        {
            IReadOnlyList<string> req = f.Definition.Requires;
            for (int i = 0; i < req.Count; i++)
            {
                ResearchFile q = Find(req[i]);
                if (q == null || !q.Closed) return false;
            }

            return true;
        }

        public ResearchStatus StatusOf(ResearchFile f)
        {
            if (f.Closed) return ResearchStatus.Closed;
            if (f.Open) return Studying == f ? ResearchStatus.Studying : ResearchStatus.Queued;
            if (!RequirementsMet(f)) return ResearchStatus.Locked;
            return EvidenceMet(f) ? ResearchStatus.Available : ResearchStatus.Gathering;
        }

        public int ClosedCount(ResearchDefinition branch = null)
        {
            int n = 0;
            for (int i = 0; i < _files.Count; i++)
            {
                if (_files[i].Closed && (branch == null || _files[i].Definition.Branch == branch.Id)) n++;
            }

            return n;
        }

        public int CountOf(ResearchStatus status)
        {
            int n = 0;
            for (int i = 0; i < _files.Count; i++) if (StatusOf(_files[i]) == status) n++;
            return n;
        }

        /// <summary>Horas hasta que se cierre un expediente abierto al ritmo actual (−1 sin ritmo o si no está abierto).</summary>
        public double HoursToClose(ResearchFile f)
        {
            double rate = Rate;
            if (!f.Open || rate <= 1e-9) return -1;
            double hours = 0;
            for (int i = 0; i < _queue.Count; i++)
            {
                hours += _queue[i].Remaining;
                if (_queue[i] == f) break;
            }

            return hours / rate;
        }

        /// <summary>Si se puede abrir un expediente ahora (sin cobrar) y, si no, por qué.</summary>
        /// <summary>
        /// Si el expediente se podría abrir ahora, sin componer el motivo (0.0.70: la revisión horaria de la Jefatura de
        /// Estado Mayor lo consulta para cada expediente disponible y no debe asignar memoria cuando falta material).
        /// </summary>
        public bool Openable(ResearchFile f)
        {
            if (!Configured || f == null || f.Closed || f.Open || !RequirementsMet(f) || !EvidenceMet(f) || _queue.Count >= QueueCapacity) return false;
            for (int i = 0; i < f.Definition.Cost.Count; i++)
            {
                if (Economy.Base.Get(f.Definition.Cost[i].Item) + 1e-9 < f.Definition.Cost[i].Amount) return false;
            }

            return true;
        }

        public ResearchResult CanOpen(ResearchFile f, out string detail)
        {
            detail = string.Empty;
            if (!Configured) return ResearchResult.NotReady;
            if (f == null) return ResearchResult.Unknown;
            if (f.Closed)
            {
                detail = "EXPEDIENTE CERRADO EL " + RearPersonnelState.When(f.ClosedAt);
                return ResearchResult.Closed;
            }

            if (f.Open)
            {
                detail = StatusOf(f) == ResearchStatus.Studying ? "EN ESTUDIO" : "EN COLA";
                return ResearchResult.AlreadyOpen;
            }

            if (!RequirementsMet(f))
            {
                detail = "REQUIERE " + MissingRequirements(f);
                return ResearchResult.RequirementMissing;
            }

            if (!EvidenceMet(f))
            {
                ResearchEvidence e = f.Definition.Evidence;
                detail = "FALTAN PRUEBAS: " + Number(Evidence(f)) + " DE " + Number(e.Amount) + " " + e.Label;
                return ResearchResult.EvidenceMissing;
            }

            if (_queue.Count >= QueueCapacity)
            {
                detail = "COLA COMPLETA (" + _queue.Count + " EXPEDIENTES)";
                return ResearchResult.QueueFull;
            }

            if (!f.Definition.Cost.IsEmpty)
            {
                for (int i = 0; i < f.Definition.Cost.Count; i++)
                {
                    if (Economy.Base.Get(f.Definition.Cost[i].Item) + 1e-9 < f.Definition.Cost[i].Amount)
                    {
                        detail = "MATERIAL INSUFICIENTE: " + f.Definition.Cost.Describe(Economy.Catalog);
                        return ResearchResult.InsufficientResources;
                    }
                }
            }

            return ResearchResult.Ok;
        }

        /// <summary>
        /// Lo mismo que <see cref="CanOpen(ResearchFile, out string)"/>, con el motivo compuesto detrás de lo que ya tenga
        /// <paramref name="detail"/> (0.0.96); si se puede abrir, no escribe nada.
        /// </summary>
        public ResearchResult CanOpen(ResearchFile f, TextComposer detail)
        {
            if (detail == null) throw new ArgumentNullException(nameof(detail));
            if (!Configured) return ResearchResult.NotReady;
            if (f == null) return ResearchResult.Unknown;
            if (f.Closed)
            {
                RearPersonnelState.AddWhen(detail.Add("EXPEDIENTE CERRADO EL "), f.ClosedAt);
                return ResearchResult.Closed;
            }

            if (f.Open)
            {
                detail.Add(StatusOf(f) == ResearchStatus.Studying ? "EN ESTUDIO" : "EN COLA");
                return ResearchResult.AlreadyOpen;
            }

            if (!RequirementsMet(f))
            {
                AddMissingRequirements(detail.Add("REQUIERE "), f);
                return ResearchResult.RequirementMissing;
            }

            if (!EvidenceMet(f))
            {
                ResearchEvidence e = f.Definition.Evidence;
                AddNumber(AddNumber(detail.Add("FALTAN PRUEBAS: "), Evidence(f)).Add(" DE "), e.Amount).Add(' ').Add(e.Label);
                return ResearchResult.EvidenceMissing;
            }

            if (_queue.Count >= QueueCapacity)
            {
                detail.Add("COLA COMPLETA (").Add(_queue.Count).Add(" EXPEDIENTES)");
                return ResearchResult.QueueFull;
            }

            if (!f.Definition.Cost.IsEmpty)
            {
                for (int i = 0; i < f.Definition.Cost.Count; i++)
                {
                    if (Economy.Base.Get(f.Definition.Cost[i].Item) + 1e-9 < f.Definition.Cost[i].Amount)
                    {
                        f.Definition.Cost.AddDescribe(detail.Add("MATERIAL INSUFICIENTE: "), Economy.Catalog);
                        return ResearchResult.InsufficientResources;
                    }
                }
            }

            return ResearchResult.Ok;
        }

        /// <summary>El mismo texto que <see cref="MissingRequirements"/>, compuesto en <paramref name="into"/> (0.0.96).</summary>
        public TextComposer AddMissingRequirements(TextComposer into, ResearchFile f)
        {
            IReadOnlyList<string> req = f.Definition.Requires;
            bool first = true;
            for (int i = 0; i < req.Count; i++)
            {
                ResearchFile q = Find(req[i]);
                if (q == null || q.Closed) continue;
                if (!first) into.Add(", ");
                into.Add(q.Code);
                first = false;
            }

            return into;
        }

        /// <summary>Signaturas de los requisitos sin cerrar: "INF-02, INF-03".</summary>
        public string MissingRequirements(ResearchFile f)
        {
            var parts = new List<string>();
            IReadOnlyList<string> req = f.Definition.Requires;
            for (int i = 0; i < req.Count; i++)
            {
                ResearchFile q = Find(req[i]);
                if (q != null && !q.Closed) parts.Add(q.Code);
            }

            return string.Join(", ", parts);
        }

        public static string Number(double value)
        {
            double r = Math.Round(value, 1);
            return Math.Abs(r - Math.Round(r)) < 1e-9 ? r.ToString("0", CultureInfo.InvariantCulture) : r.ToString("0.0", CultureInfo.InvariantCulture);
        }

        public static string Hours(double hours)
        {
            if (hours < 0) return "—";
            if (hours < 48) return Number(Math.Ceiling(hours * 10) / 10) + " H";
            return Number(Math.Round(hours / 24, 1)) + " DÍAS";
        }

        /// <summary>El mismo texto que <see cref="Number"/>, compuesto en <paramref name="into"/> (0.0.96).</summary>
        public static TextComposer AddNumber(TextComposer into, double value)
        {
            double r = Math.Round(value, 1);
            return into.Add(r, Math.Abs(r - Math.Round(r)) < 1e-9 ? "0" : "0.0");
        }

        /// <summary>El mismo texto que <see cref="Hours"/>, compuesto en <paramref name="into"/> (0.0.96).</summary>
        public static TextComposer AddHours(TextComposer into, double hours)
        {
            if (hours < 0) return into.Add("—");
            if (hours < 48) return AddNumber(into, Math.Ceiling(hours * 10) / 10).Add(" H");
            return AddNumber(into, Math.Round(hours / 24, 1)).Add(" DÍAS");
        }

        public static string Source(ResearchDefinition d) => SourcePrefix + d.Id;

        // ---------------------------------------------------------------- Cambios

        internal void Open(ResearchFile f, long now)
        {
            Economy.Base.TrySpend(f.Definition.Cost);
            f.Open = true;
            f.OpenedAt = now;
            _queue.Add(f);
            TotalOpened++;
            Touch();
        }

        /// <summary>
        /// Anula un expediente abierto: devuelve todo el material si no se empezó y la parte del catálogo si sí; pierde
        /// su avance. <paramref name="lost"/> es el material devuelto que no cabe en Base Central.
        /// </summary>
        internal double Cancel(ResearchFile f, out double lost)
        {
            double share = f.Progress > 1e-9 ? Office.Refund : 1;
            lost = 0;
            for (int i = 0; share > 0 && i < f.Definition.Cost.Count; i++)
            {
                double amount = f.Definition.Cost[i].Amount * share;
                lost += amount - Economy.Base.Add(f.Definition.Cost[i].Item, amount);
            }

            f.Open = false;
            f.Progress = 0;
            f.OpenedAt = -1;
            _queue.Remove(f);
            TotalCancelled++;
            Touch();
            return share;
        }

        /// <summary>Pasa un expediente en cola a estudio; el que estaba en estudio queda segundo con su avance.</summary>
        internal void Prioritize(ResearchFile f)
        {
            _queue.Remove(f);
            _queue.Insert(0, f);
            Touch();
        }

        /// <summary>Dedica horas de estudio a la cola; los expedientes que se completan se cierran y pasan a <paramref name="closed"/>.</summary>
        internal void Advance(double hours, long now, List<ResearchFile> closed)
        {
            while (hours > 1e-12 && _queue.Count > 0)
            {
                ResearchFile f = _queue[0];
                double used = Math.Min(hours, f.Remaining);
                f.Progress += used;
                hours -= used;
                TotalStudied += used;
                DayStudied += used;
                if (f.Remaining > 1e-9) break;
                Close(f, now);
                closed?.Add(f);
            }

            if (hours > 1e-12) IdleHours += hours;
            Touch();
        }

        internal void Close(ResearchFile f, long now)
        {
            f.Progress = f.Definition.Hours;
            f.Open = false;
            f.Closed = true;
            f.ClosedAt = now;
            _queue.Remove(f);
            TotalClosed++;
            DayClosed++;
            _modifiers?.SetSource(Source(f.Definition), f.Definition.Effects);
            Touch();
        }

        /// <summary>Rehace las fuentes de modificadores de los expedientes cerrados.</summary>
        public void ApplyAll()
        {
            if (_modifiers == null) return;
            _modifiers.ClearSourcesWithPrefix(SourcePrefix);
            for (int i = 0; i < _files.Count; i++)
            {
                if (_files[i].Closed) _modifiers.SetSource(Source(_files[i].Definition), _files[i].Definition.Effects);
            }
        }

        internal void AddReport(ResearchReport report)
        {
            _reports.Insert(0, report);
            while (_reports.Count > MaxReports) _reports.RemoveAt(_reports.Count - 1);
            Touch();
        }

        internal void Note(long minute, string text)
        {
            _journal.Insert(0, new ResearchEntry { Minute = minute, Text = text });
            while (_journal.Count > MaxJournal) _journal.RemoveAt(_journal.Count - 1);
        }

        // ---------------------------------------------------------------- Guardado

        public string SaveKey => "prog.research";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            if (!Configured) return root;
            root.Set("started", Started).Set("now", Now).Set("opened", TotalOpened).Set("closed", TotalClosed).Set("cancelled", TotalCancelled)
                .Set("studied", TotalStudied).Set("idle", IdleHours).Set("ds", DayStudied).Set("dc", DayClosed);
            var files = new JsonArray();
            for (int i = 0; i < _files.Count; i++)
            {
                ResearchFile f = _files[i];
                if (!f.Open && !f.Closed && !f.Announced && f.Progress <= 0) continue;
                files.Add(new JsonObject().Set("id", f.Id).Set("p", f.Progress).Set("o", f.Open).Set("c", f.Closed).Set("oa", f.OpenedAt).Set("ca", f.ClosedAt).Set("an", f.Announced));
            }

            root.Set("files", files);
            var queue = new JsonArray();
            for (int i = 0; i < _queue.Count; i++) queue.Add(_queue[i].Id);
            root.Set("queue", queue);
            var reports = new JsonArray();
            for (int i = 0; i < _reports.Count; i++)
            {
                ResearchReport r = _reports[i];
                reports.Add(new JsonObject().Set("d", r.Day).Set("m", r.Minute).Set("r", r.Rate).Set("s", r.Studied).Set("c", r.Closed).Set("x", r.Text));
            }

            root.Set("reports", reports);
            var journal = new JsonArray();
            for (int i = 0; i < _journal.Count; i++) journal.Add(new JsonObject().Set("m", _journal[i].Minute).Set("x", _journal[i].Text));
            root.Set("log", journal);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            for (int i = 0; i < _files.Count; i++)
            {
                ResearchFile f = _files[i];
                f.Progress = 0;
                f.Open = false;
                f.Closed = false;
                f.OpenedAt = -1;
                f.ClosedAt = -1;
                f.Announced = false;
            }

            _queue.Clear();
            _reports.Clear();
            _journal.Clear();
            Started = state.GetBool("started", false);
            Now = state.GetLong("now", -1);
            TotalOpened = Math.Max(0, state.GetInt("opened", 0));
            TotalClosed = Math.Max(0, state.GetInt("closed", 0));
            TotalCancelled = Math.Max(0, state.GetInt("cancelled", 0));
            TotalStudied = Math.Max(0, state.GetDouble("studied", 0));
            IdleHours = Math.Max(0, state.GetDouble("idle", 0));
            DayStudied = Math.Max(0, state.GetDouble("ds", 0));
            DayClosed = Math.Max(0, state.GetInt("dc", 0));
            JsonArray files = state.GetArray("files", true);
            for (int i = 0; files != null && i < files.Count; i++)
            {
                JsonObject o = files[i].AsObject();
                ResearchFile f = Find(o.GetString("id", string.Empty));
                if (f == null)
                {
                    context?.Warn("INVESTIGACIÓN: EXPEDIENTE RETIRADO DEL CATÁLOGO " + o.GetString("id", string.Empty) + ".");
                    continue;
                }

                f.Closed = o.GetBool("c", false);
                f.Open = !f.Closed && o.GetBool("o", false);
                f.Progress = f.Closed ? f.Definition.Hours : Math.Max(0, Math.Min(f.Definition.Hours, o.GetDouble("p", 0)));
                f.OpenedAt = o.GetLong("oa", -1);
                f.ClosedAt = f.Closed ? o.GetLong("ca", -1) : -1;
                f.Announced = o.GetBool("an", false);
            }

            JsonArray queue = state.GetArray("queue", true);
            for (int i = 0; queue != null && i < queue.Count; i++)
            {
                ResearchFile f = Find(queue[i].AsString());
                if (f != null && f.Open && !_queue.Contains(f)) _queue.Add(f);
            }

            for (int i = 0; i < _files.Count; i++)
            {
                if (_files[i].Open && !_queue.Contains(_files[i])) _queue.Add(_files[i]);
            }

            JsonArray reports = state.GetArray("reports", true);
            for (int i = 0; reports != null && i < reports.Count && i < MaxReports; i++)
            {
                JsonObject o = reports[i].AsObject();
                _reports.Add(new ResearchReport
                {
                    Day = o.GetLong("d", 0), Minute = o.GetLong("m", 0), Rate = o.GetDouble("r", 0), Studied = o.GetDouble("s", 0), Closed = o.GetInt("c", 0),
                    Text = o.GetString("x", string.Empty),
                });
            }

            JsonArray journal = state.GetArray("log", true);
            for (int i = 0; journal != null && i < journal.Count && i < MaxJournal; i++)
            {
                JsonObject o = journal[i].AsObject();
                _journal.Add(new ResearchEntry { Minute = o.GetLong("m", 0), Text = o.GetString("x", string.Empty) });
            }

            ApplyAll();
            Touch();
        }

        public void WriteStateHash(StateHasher hasher)
        {
            if (!Configured) return;
            hasher.Add(Started).Add(Now).Add(TotalOpened).Add(TotalClosed).Add(TotalCancelled).Add(TotalStudied).Add(IdleHours).Add(DayStudied).Add(DayClosed);
            for (int i = 0; i < _files.Count; i++)
            {
                ResearchFile f = _files[i];
                hasher.Add(f.Progress).Add(f.Open).Add(f.Closed).Add(f.OpenedAt).Add(f.ClosedAt).Add(f.Announced);
            }

            for (int i = 0; i < _queue.Count; i++) hasher.Add(_queue[i].Index);
        }
    }
}
