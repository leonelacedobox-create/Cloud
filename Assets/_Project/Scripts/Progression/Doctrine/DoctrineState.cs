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
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Unlocks;

namespace Retaguardia.Progression.Doctrine
{
    /// <summary>Situación de un expediente de doctrina (0.0.61).</summary>
    public enum DoctrineStatus : byte
    {
        /// <summary>Le faltan expedientes previos por codificar.</summary>
        Locked = 0,

        /// <summary>Requisitos codificados; faltan pruebas en esta campaña.</summary>
        Gathering = 1,

        /// <summary>Se puede redactar.</summary>
        Available = 2,

        /// <summary>Redacción empezada y suspendida en esta campaña: conserva su avance.</summary>
        Suspended = 3,

        /// <summary>En redacción: la oficina le dedica sus horas.</summary>
        Drafting = 4,

        /// <summary>Codificado: sus normas rigen en todas las campañas.</summary>
        Codified = 5,
    }

    /// <summary>Resultado de una orden a la Oficina de Doctrina (0.0.61).</summary>
    public enum DoctrineResult : byte
    {
        Ok = 0,
        NotReady = 1,
        OfficeClosed = 2,
        Unknown = 3,
        Codified = 4,
        RequirementMissing = 5,
        EvidenceMissing = 6,
        Unchanged = 7,
        NotDrafting = 8,
    }

    /// <summary>Un expediente de doctrina del catálogo: avance en la campaña y codificación permanente (0.0.61).</summary>
    public sealed class DoctrineDocument
    {
        internal DoctrineDocument(DoctrineDefinition definition, DoctrineDefinition branch, int index)
        {
            Definition = definition;
            Branch = branch;
            Index = index;
        }

        public DoctrineDefinition Definition { get; }

        public DoctrineDefinition Branch { get; }

        public int Index { get; }

        public string Id => Definition.Id;

        public string Code => Definition.Code;

        /// <summary>"DOC-IND-1 PROCEDIMIENTO DE PRENSA MANUAL".</summary>
        public string Title => Definition.Code + " " + Definition.Name;

        /// <summary>El mismo texto que <see cref="Title"/>, compuesto en <paramref name="into"/> (0.0.93).</summary>
        public TextComposer AddTitle(TextComposer into)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            return into.Add(Definition.Code).Add(' ').Add(Definition.Name);
        }

        /// <summary>Horas de redacción acumuladas en esta campaña.</summary>
        public double Progress { get; internal set; }

        public double Remaining => Math.Max(0, Definition.Hours - Progress);

        public double Fraction => Definition.Hours > 0 ? Math.Max(0, Math.Min(1, Progress / Definition.Hours)) : 0;

        /// <summary>Codificado: permanente, pasa a cada campaña nueva.</summary>
        public bool Codified { get; internal set; }

        /// <summary>Campaña en que se codificó (1 la primera).</summary>
        public int CodifiedCampaign { get; internal set; }

        /// <summary>Minuto de esa campaña en que se codificó.</summary>
        public long CodifiedAt { get; internal set; } = -1;

        /// <summary>Codificado en una campaña anterior a la que está en curso.</summary>
        public bool Inherited { get; internal set; }

        /// <summary>Ya se dio parte, en esta campaña, de que tiene sus pruebas reunidas.</summary>
        public bool Announced { get; internal set; }

        public override string ToString() => Code;
    }

    /// <summary>Parte diario de la Oficina de Doctrina.</summary>
    public sealed class DoctrineReport
    {
        public long Day { get; internal set; }

        public long Minute { get; internal set; }

        public double Rate { get; internal set; }

        /// <summary>Horas de redacción de las últimas 24 h.</summary>
        public double Drafted { get; internal set; }

        /// <summary>Expedientes codificados en las últimas 24 h.</summary>
        public int Codified { get; internal set; }

        public string Text { get; internal set; } = string.Empty;
    }

    /// <summary>Asiento del diario de la oficina: redacciones, suspensiones y codificaciones.</summary>
    public sealed class DoctrineEntry
    {
        public long Minute { get; internal set; }

        public string Text { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// Oficina de Doctrina (0.0.61, guardado <c>prog.doctrine</c>, legado <c>prog.doctrine</c>). Abre con la
    /// autorización <c>unl.tab.doctrine</c>; sus oficiales redactan un expediente a la vez sobre las pruebas de la
    /// campaña en curso. Al completarse, el expediente queda codificado: sus normas rigen como fuentes de
    /// modificadores <c>doc:&lt;id&gt;</c> y su redacción ingresa expedientes de doctrina en el archivo de Base Central.
    /// En el repliegue estratégico pasan a la campaña nueva los expedientes codificados y los totales de la oficina;
    /// el avance de redacción, las pruebas y los avisos son de cada campaña y se pierden con ella.
    /// </summary>
    public sealed class DoctrineState : IStateHashContributor, ISaveParticipant, ILegacyParticipant
    {
        public const string Callsign = "OFICINA DE DOCTRINA";

        public const string SourcePrefix = "doc:";

        public const string UnlockId = "unl.tab.doctrine";

        public const int MaxReports = 7;

        public const int MaxJournal = 16;

        private readonly List<DoctrineDocument> _documents = new List<DoctrineDocument>();
        private readonly Dictionary<string, DoctrineDocument> _byId = new Dictionary<string, DoctrineDocument>(StringComparer.Ordinal);
        private readonly List<DoctrineReport> _reports = new List<DoctrineReport>();
        private readonly List<DoctrineEntry> _journal = new List<DoctrineEntry>();
        private readonly ModifierRegistry _modifiers;
        private readonly CampaignCounters _counters;
        private readonly UnlockState _unlocks;
        private readonly PrestigeState _prestige;
        private readonly ItemId _item;

        public DoctrineState(GameCatalog catalog, EconomyState economy, ModifierRegistry modifiers, CampaignCounters counters, UnlockState unlocks, PrestigeState prestige)
        {
            Catalog = Guard.NotNull(catalog, nameof(catalog));
            Economy = economy;
            _modifiers = modifiers;
            _counters = counters;
            _unlocks = unlocks;
            _prestige = prestige;
            Configured = catalog.HasDoctrine && economy != null && economy.Catalog.TryGet(catalog.DoctrineOffice.Item, out _item);
            if (!Configured) return;
            Office = catalog.DoctrineOffice;
            for (int i = 0; i < catalog.DoctrineDocuments.Count; i++)
            {
                DoctrineDefinition d = catalog.DoctrineDocuments[i];
                DoctrineDefinition branch;
                catalog.Doctrine.TryGet(d.Branch, out branch);
                var doc = new DoctrineDocument(d, branch, _documents.Count);
                _documents.Add(doc);
                _byId[d.Id] = doc;
            }
        }

        public GameCatalog Catalog { get; }

        public EconomyState Economy { get; }

        public bool Configured { get; }

        public DoctrineDefinition Office { get; }

        public IReadOnlyList<DoctrineDocument> Documents => _documents;

        public IReadOnlyList<DoctrineDefinition> Branches => Catalog.DoctrineBranches;

        public IReadOnlyList<DoctrineReport> Reports => _reports;

        public IReadOnlyList<DoctrineEntry> Journal => _journal;

        /// <summary>Expediente en redacción (null si la mesa está libre).</summary>
        public DoctrineDocument Drafting { get; internal set; }

        public bool Started { get; internal set; }

        /// <summary>Ya se dio parte de constitución de la oficina en esta campaña.</summary>
        public bool Constituted { get; internal set; }

        public long Now { get; internal set; } = -1;

        public int Revision { get; private set; }

        /// <summary>Horas de redacción de esta campaña.</summary>
        public double CampaignHours { get; internal set; }

        /// <summary>Horas de redacción perdidas con la mesa libre en esta campaña.</summary>
        public double IdleHours { get; internal set; }

        /// <summary>Expedientes codificados en esta campaña.</summary>
        public int CampaignCodified { get; internal set; }

        /// <summary>Expedientes de doctrina ingresados en el archivo en esta campaña.</summary>
        public double CampaignReward { get; internal set; }

        /// <summary>Horas de redacción de todas las campañas anteriores (legado).</summary>
        public double PastHours { get; internal set; }

        /// <summary>Expedientes de doctrina ingresados en todas las campañas anteriores (legado).</summary>
        public double PastReward { get; internal set; }

        /// <summary>Expedientes codificados recibidos de campañas anteriores al abrir esta.</summary>
        public int InheritedCount { get; internal set; }

        public double DayDrafted { get; internal set; }

        public int DayCodified { get; internal set; }

        public double TotalHours => PastHours + CampaignHours;

        public double TotalReward => PastReward + CampaignReward;

        /// <summary>Campaña en curso (1 sin prestigio).</summary>
        public int Campaign => _prestige != null && _prestige.Configured ? _prestige.Campaign : 1;

        /// <summary>La Oficina de Doctrina está constituida (autorización concedida).</summary>
        public bool Open => Configured && (_unlocks == null || !_unlocks.Definitions.Contains(UnlockId) || _unlocks.IsUnlocked(UnlockId));

        internal void Touch() => Revision++;

        // ---------------------------------------------------------------- Ritmo

        /// <summary>Oficiales: plantilla más los que añade la doctrina, hasta el tope.</summary>
        public int Officers
        {
            get
            {
                if (!Configured) return 0;
                double extra = _modifiers != null ? _modifiers.Apply(StatKeys.DoctrineOfficers, 0) : 0;
                return Math.Max(0, Math.Min(Office.MaxOfficers, Office.Officers + (int)Math.Floor(extra + 1e-9)));
            }
        }

        /// <summary>Velocidad de redacción.</summary>
        public double Speed => _modifiers != null ? Math.Max(0, _modifiers.Factor(StatKeys.DoctrineSpeed)) : 1;

        /// <summary>Horas de redacción por hora.</summary>
        public double Rate => Configured ? Officers * Office.HoursPerOfficer * Speed : 0;

        // ---------------------------------------------------------------- Consultas

        public DoctrineDocument Find(string id)
        {
            DoctrineDocument d;
            return id != null && _byId.TryGetValue(id, out d) ? d : null;
        }

        public double Evidence(DoctrineDocument d) => d.Definition.Evidence != null && _counters != null ? _counters.Get(d.Definition.Evidence.Counter) : 0;

        /// <summary>
        /// Las pruebas reunidas, como mucho la cifra pedida (0.0.93; el tope no baja de 1e-9). Lo que se muestra, su
        /// fracción y si alcanzan salen igual que de <see cref="Evidence"/>, y una lectura abierta no cuenta lo que
        /// sigue subiendo el contador una vez reunidas.
        /// </summary>
        public double EvidenceUpTo(DoctrineDocument d) =>
            d.Definition.Evidence != null && _counters != null ? _counters.UpTo(d.Definition.Evidence.Counter, Math.Max(d.Definition.Evidence.Amount, 1e-9)) : 0;

        public bool EvidenceMet(DoctrineDocument d) => d.Definition.Evidence == null || EvidenceUpTo(d) + 1e-9 >= d.Definition.Evidence.Amount;

        public double EvidenceFraction(DoctrineDocument d)
        {
            if (d.Definition.Evidence == null || d.Definition.Evidence.Amount <= 0) return 1;
            return Math.Max(0, Math.Min(1, EvidenceUpTo(d) / d.Definition.Evidence.Amount));
        }

        public bool RequirementsMet(DoctrineDocument d)
        {
            IReadOnlyList<string> req = d.Definition.Requires;
            for (int i = 0; i < req.Count; i++)
            {
                DoctrineDocument q = Find(req[i]);
                if (q == null || !q.Codified) return false;
            }

            return true;
        }

        public DoctrineStatus StatusOf(DoctrineDocument d)
        {
            if (d.Codified) return DoctrineStatus.Codified;
            if (Drafting == d) return DoctrineStatus.Drafting;
            if (!RequirementsMet(d)) return DoctrineStatus.Locked;
            if (d.Progress > 1e-9) return DoctrineStatus.Suspended;
            return EvidenceMet(d) ? DoctrineStatus.Available : DoctrineStatus.Gathering;
        }

        public int CountOf(DoctrineStatus status)
        {
            int n = 0;
            for (int i = 0; i < _documents.Count; i++) if (StatusOf(_documents[i]) == status) n++;
            return n;
        }

        public int CodifiedCount(DoctrineDefinition branch = null)
        {
            int n = 0;
            for (int i = 0; i < _documents.Count; i++)
            {
                if (_documents[i].Codified && (branch == null || _documents[i].Definition.Branch == branch.Id)) n++;
            }

            return n;
        }

        /// <summary>Expedientes de doctrina que ingresaron en el archivo los codificados, en total.</summary>
        public double CodifiedReward()
        {
            double n = 0;
            for (int i = 0; i < _documents.Count; i++) if (_documents[i].Codified) n += _documents[i].Definition.Reward;
            return n;
        }

        /// <summary>Horas hasta codificar el expediente en redacción al ritmo actual (−1 sin ritmo o sin redacción).</summary>
        public double HoursToCodify(DoctrineDocument d)
        {
            double rate = Rate;
            if (d == null || rate <= 1e-9) return -1;
            return d.Remaining / rate;
        }

        /// <summary>Si se puede redactar un expediente ahora y, si no, por qué.</summary>
        public DoctrineResult CanDraft(DoctrineDocument d, out string detail)
        {
            detail = string.Empty;
            if (!Configured) return DoctrineResult.NotReady;
            if (!Open)
            {
                detail = "OFICINA DE DOCTRINA SIN CONSTITUIR";
                return DoctrineResult.OfficeClosed;
            }

            if (d == null) return DoctrineResult.Unknown;
            if (d.Codified)
            {
                detail = "CODIFICADO EN LA CAMPAÑA " + d.CodifiedCampaign;
                return DoctrineResult.Codified;
            }

            if (Drafting == d)
            {
                detail = "YA EN REDACCIÓN";
                return DoctrineResult.Unchanged;
            }

            if (!RequirementsMet(d))
            {
                detail = "REQUIERE " + MissingRequirements(d) + " CODIFICADO";
                return DoctrineResult.RequirementMissing;
            }

            if (d.Progress <= 1e-9 && !EvidenceMet(d))
            {
                ResearchEvidence e = d.Definition.Evidence;
                detail = "FALTAN PRUEBAS: " + Number(Evidence(d)) + " DE " + Number(e.Amount) + " " + e.Label;
                return DoctrineResult.EvidenceMissing;
            }

            return DoctrineResult.Ok;
        }

        /// <summary>
        /// Lo mismo que <see cref="CanDraft(DoctrineDocument, out string)"/>, con el motivo compuesto detrás de lo que ya
        /// tenga <paramref name="detail"/> (0.0.93); si se puede redactar, no escribe nada.
        /// </summary>
        public DoctrineResult CanDraft(DoctrineDocument d, TextComposer detail)
        {
            if (detail == null) throw new ArgumentNullException(nameof(detail));
            if (!Configured) return DoctrineResult.NotReady;
            if (!Open)
            {
                detail.Add("OFICINA DE DOCTRINA SIN CONSTITUIR");
                return DoctrineResult.OfficeClosed;
            }

            if (d == null) return DoctrineResult.Unknown;
            if (d.Codified)
            {
                detail.Add("CODIFICADO EN LA CAMPAÑA ").Add(d.CodifiedCampaign);
                return DoctrineResult.Codified;
            }

            if (Drafting == d)
            {
                detail.Add("YA EN REDACCIÓN");
                return DoctrineResult.Unchanged;
            }

            if (!RequirementsMet(d))
            {
                AddMissingRequirements(detail.Add("REQUIERE "), d).Add(" CODIFICADO");
                return DoctrineResult.RequirementMissing;
            }

            if (d.Progress <= 1e-9 && !EvidenceMet(d))
            {
                ResearchEvidence e = d.Definition.Evidence;
                AddNumber(AddNumber(detail.Add("FALTAN PRUEBAS: "), Evidence(d)).Add(" DE "), e.Amount).Add(' ').Add(e.Label);
                return DoctrineResult.EvidenceMissing;
            }

            return DoctrineResult.Ok;
        }

        /// <summary>El mismo texto que <see cref="MissingRequirements"/>, compuesto en <paramref name="into"/> (0.0.93).</summary>
        public TextComposer AddMissingRequirements(TextComposer into, DoctrineDocument d)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            IReadOnlyList<string> req = d.Definition.Requires;
            bool first = true;
            for (int i = 0; i < req.Count; i++)
            {
                DoctrineDocument q = Find(req[i]);
                if (q == null || q.Codified) continue;
                if (!first) into.Add(", ");
                into.Add(q.Code);
                first = false;
            }

            return into;
        }

        /// <summary>Signaturas de los requisitos sin codificar: "DOC-IND-1".</summary>
        public string MissingRequirements(DoctrineDocument d)
        {
            var parts = new List<string>();
            IReadOnlyList<string> req = d.Definition.Requires;
            for (int i = 0; i < req.Count; i++)
            {
                DoctrineDocument q = Find(req[i]);
                if (q != null && !q.Codified) parts.Add(q.Code);
            }

            return string.Join(", ", parts);
        }

        /// <summary>Normas en vigor de los expedientes codificados: "TALLER MANUAL +5 % · VIGILANCIA +4 %".</summary>
        public string InForce()
        {
            var parts = new List<string>();
            for (int i = 0; i < _documents.Count; i++) if (_documents[i].Codified) parts.Add(_documents[i].Definition.Measures);
            return string.Join(" · ", parts);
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

        /// <summary>El mismo texto que <see cref="Number"/>, compuesto en <paramref name="into"/> (0.0.93).</summary>
        public static TextComposer AddNumber(TextComposer into, double value)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            double r = Math.Round(value, 1);
            return into.Add(r, Math.Abs(r - Math.Round(r)) < 1e-9 ? "0" : "0.0");
        }

        /// <summary>El mismo texto que <see cref="Hours"/>, compuesto en <paramref name="into"/> (0.0.93).</summary>
        public static TextComposer AddHours(TextComposer into, double hours)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            if (hours < 0) return into.Add("—");
            if (hours < 48) return AddNumber(into, Math.Ceiling(hours * 10) / 10).Add(" H");
            return AddNumber(into, Math.Round(hours / 24, 1)).Add(" DÍAS");
        }

        public static string Source(DoctrineDefinition d) => SourcePrefix + d.Id;

        // ---------------------------------------------------------------- Cambios

        /// <summary>Pone un expediente en redacción. Devuelve el que estaba en redacción, que queda suspendido con su avance.</summary>
        internal DoctrineDocument Draft(DoctrineDocument d)
        {
            DoctrineDocument previous = Drafting;
            Drafting = d;
            Touch();
            return previous;
        }

        internal DoctrineDocument Suspend()
        {
            DoctrineDocument previous = Drafting;
            Drafting = null;
            Touch();
            return previous;
        }

        /// <summary>Dedica una hora de redacción. Devuelve el expediente que se codifica (o null) y el artículo ingresado.</summary>
        internal DoctrineDocument Advance(double hours, long now, out double reward)
        {
            reward = 0;
            DayDrafted += Drafting != null ? Math.Min(hours, Drafting.Remaining) : 0;
            if (Drafting == null)
            {
                IdleHours += hours;
                Touch();
                return null;
            }

            DoctrineDocument d = Drafting;
            double used = Math.Min(hours, d.Remaining);
            d.Progress += used;
            CampaignHours += used;
            if (hours - used > 1e-12) IdleHours += hours - used;
            Touch();
            if (d.Remaining > 1e-9) return null;
            reward = Codify(d, now);
            return d;
        }

        internal double Codify(DoctrineDocument d, long now)
        {
            d.Progress = d.Definition.Hours;
            d.Codified = true;
            d.CodifiedCampaign = Campaign;
            d.CodifiedAt = now;
            d.Inherited = false;
            if (Drafting == d) Drafting = null;
            CampaignCodified++;
            DayCodified++;
            _modifiers?.SetSource(Source(d.Definition), d.Definition.Effects);
            double added = d.Definition.Reward > 0 ? Economy.Base.Add(_item, d.Definition.Reward) : 0;
            CampaignReward += added;
            Touch();
            return added;
        }

        /// <summary>Rehace las fuentes de modificadores de los expedientes codificados.</summary>
        public void ApplyAll()
        {
            if (_modifiers == null) return;
            _modifiers.ClearSourcesWithPrefix(SourcePrefix);
            for (int i = 0; i < _documents.Count; i++)
            {
                if (_documents[i].Codified) _modifiers.SetSource(Source(_documents[i].Definition), _documents[i].Definition.Effects);
            }
        }

        internal void AddReport(DoctrineReport report)
        {
            _reports.Insert(0, report);
            while (_reports.Count > MaxReports) _reports.RemoveAt(_reports.Count - 1);
            Touch();
        }

        internal void Note(long minute, string text)
        {
            _journal.Insert(0, new DoctrineEntry { Minute = minute, Text = text });
            while (_journal.Count > MaxJournal) _journal.RemoveAt(_journal.Count - 1);
        }

        // ---------------------------------------------------------------- Legado del repliegue

        public string LegacyKey => "prog.doctrine";

        public JsonObject CaptureLegacy()
        {
            if (!Configured) return null;
            var codified = new JsonArray();
            for (int i = 0; i < _documents.Count; i++)
            {
                DoctrineDocument d = _documents[i];
                if (d.Codified) codified.Add(new JsonObject().Set("id", d.Id).Set("cc", d.CodifiedCampaign).Set("ca", d.CodifiedAt));
            }

            return new JsonObject().Set("codified", codified).Set("hours", TotalHours).Set("reward", TotalReward);
        }

        /// <summary>
        /// Recibe la doctrina codificada en campañas anteriores: los expedientes quedan codificados y heredados, sus
        /// normas en vigor desde el primer minuto. Los expedientes de doctrina que ingresaron ya viajan con el archivo.
        /// </summary>
        public void ApplyLegacy(JsonObject legacy)
        {
            if (!Configured || legacy == null) return;
            PastHours = Math.Max(0, legacy.GetDouble("hours", 0));
            PastReward = Math.Max(0, legacy.GetDouble("reward", 0));
            InheritedCount = 0;
            JsonArray codified = legacy.GetArray("codified", true);
            for (int i = 0; codified != null && i < codified.Count; i++)
            {
                JsonObject o = codified[i].AsObject();
                DoctrineDocument d = Find(o.GetString("id", string.Empty));
                if (d == null || d.Codified) continue;
                d.Codified = true;
                d.Inherited = true;
                d.Progress = d.Definition.Hours;
                d.CodifiedCampaign = Math.Max(1, o.GetInt("cc", 1));
                d.CodifiedAt = o.GetLong("ca", -1);
                InheritedCount++;
            }

            ApplyAll();
            Touch();
        }

        // ---------------------------------------------------------------- Guardado

        public string SaveKey => "prog.doctrine";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            if (!Configured) return root;
            root.Set("started", Started).Set("constituted", Constituted).Set("now", Now).Set("drafting", Drafting != null ? Drafting.Id : string.Empty)
                .Set("hours", CampaignHours).Set("idle", IdleHours).Set("codified", CampaignCodified).Set("reward", CampaignReward)
                .Set("pastHours", PastHours).Set("pastReward", PastReward).Set("inherited", InheritedCount).Set("dd", DayDrafted).Set("dc", DayCodified);
            var documents = new JsonArray();
            for (int i = 0; i < _documents.Count; i++)
            {
                DoctrineDocument d = _documents[i];
                if (!d.Codified && !d.Announced && d.Progress <= 0) continue;
                documents.Add(new JsonObject().Set("id", d.Id).Set("p", d.Progress).Set("c", d.Codified).Set("cc", d.CodifiedCampaign).Set("ca", d.CodifiedAt)
                    .Set("inh", d.Inherited).Set("an", d.Announced));
            }

            root.Set("documents", documents);
            var reports = new JsonArray();
            for (int i = 0; i < _reports.Count; i++)
            {
                DoctrineReport r = _reports[i];
                reports.Add(new JsonObject().Set("d", r.Day).Set("m", r.Minute).Set("r", r.Rate).Set("h", r.Drafted).Set("c", r.Codified).Set("x", r.Text));
            }

            root.Set("reports", reports);
            var journal = new JsonArray();
            for (int i = 0; i < _journal.Count; i++) journal.Add(new JsonObject().Set("m", _journal[i].Minute).Set("x", _journal[i].Text));
            root.Set("log", journal);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            for (int i = 0; i < _documents.Count; i++)
            {
                DoctrineDocument d = _documents[i];
                d.Progress = 0;
                d.Codified = false;
                d.CodifiedCampaign = 0;
                d.CodifiedAt = -1;
                d.Inherited = false;
                d.Announced = false;
            }

            _reports.Clear();
            _journal.Clear();
            Drafting = null;
            Started = state.GetBool("started", false);
            Constituted = state.GetBool("constituted", false);
            Now = state.GetLong("now", -1);
            CampaignHours = Math.Max(0, state.GetDouble("hours", 0));
            IdleHours = Math.Max(0, state.GetDouble("idle", 0));
            CampaignCodified = Math.Max(0, state.GetInt("codified", 0));
            CampaignReward = Math.Max(0, state.GetDouble("reward", 0));
            PastHours = Math.Max(0, state.GetDouble("pastHours", 0));
            PastReward = Math.Max(0, state.GetDouble("pastReward", 0));
            InheritedCount = Math.Max(0, state.GetInt("inherited", 0));
            DayDrafted = Math.Max(0, state.GetDouble("dd", 0));
            DayCodified = Math.Max(0, state.GetInt("dc", 0));
            JsonArray documents = state.GetArray("documents", true);
            for (int i = 0; documents != null && i < documents.Count; i++)
            {
                JsonObject o = documents[i].AsObject();
                DoctrineDocument d = Find(o.GetString("id", string.Empty));
                if (d == null)
                {
                    context?.Warn("DOCTRINA: EXPEDIENTE RETIRADO DEL CATÁLOGO " + o.GetString("id", string.Empty) + ".");
                    continue;
                }

                d.Codified = o.GetBool("c", false);
                d.Progress = d.Codified ? d.Definition.Hours : Math.Max(0, Math.Min(d.Definition.Hours, o.GetDouble("p", 0)));
                d.CodifiedCampaign = d.Codified ? Math.Max(1, o.GetInt("cc", 1)) : 0;
                d.CodifiedAt = d.Codified ? o.GetLong("ca", -1) : -1;
                d.Inherited = d.Codified && o.GetBool("inh", false);
                d.Announced = o.GetBool("an", false);
            }

            DoctrineDocument drafting = Find(state.GetString("drafting", string.Empty));
            if (drafting != null && !drafting.Codified) Drafting = drafting;
            JsonArray reports = state.GetArray("reports", true);
            for (int i = 0; reports != null && i < reports.Count && i < MaxReports; i++)
            {
                JsonObject o = reports[i].AsObject();
                _reports.Add(new DoctrineReport
                {
                    Day = o.GetLong("d", 0), Minute = o.GetLong("m", 0), Rate = o.GetDouble("r", 0), Drafted = o.GetDouble("h", 0), Codified = o.GetInt("c", 0),
                    Text = o.GetString("x", string.Empty),
                });
            }

            JsonArray journal = state.GetArray("log", true);
            for (int i = 0; journal != null && i < journal.Count && i < MaxJournal; i++)
            {
                JsonObject o = journal[i].AsObject();
                _journal.Add(new DoctrineEntry { Minute = o.GetLong("m", 0), Text = o.GetString("x", string.Empty) });
            }

            ApplyAll();
            Touch();
        }

        public void WriteStateHash(StateHasher hasher)
        {
            if (!Configured) return;
            hasher.Add(Started).Add(Constituted).Add(Now).Add(Drafting != null ? Drafting.Index : -1).Add(CampaignHours).Add(IdleHours).Add(CampaignCodified)
                .Add(CampaignReward).Add(PastHours).Add(PastReward).Add(InheritedCount).Add(DayDrafted).Add(DayCodified);
            for (int i = 0; i < _documents.Count; i++)
            {
                DoctrineDocument d = _documents[i];
                hasher.Add(d.Progress).Add(d.Codified).Add(d.CodifiedCampaign).Add(d.CodifiedAt).Add(d.Inherited).Add(d.Announced);
            }
        }
    }
}
