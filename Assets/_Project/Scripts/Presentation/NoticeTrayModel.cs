using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Honours;
using Retaguardia.Core;
using Retaguardia.Core.Events;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;
using Retaguardia.Progression.Contracts;
using Retaguardia.Progression.Incidents;
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Research;
using Retaguardia.Progression.Upgrades;
using Retaguardia.Simulation.Integrity;

namespace Retaguardia.Presentation
{
    /// <summary>Qué avisos lista la bandeja.</summary>
    public enum NoticeFilter
    {
        All = 0,
        Unread = 1,
        Held = 2,
    }

    /// <summary>Un aviso de la bandeja: novedad del bus de eventos o condición del estado de la partida.</summary>
    public sealed class NoticeRow
    {
        public int Serial { get; internal set; }

        public NoticeDefinition Kind { get; internal set; }

        /// <summary>Asunto dentro de su clase (la obra, el incidente, el artículo).</summary>
        public string Subject { get; internal set; } = string.Empty;

        public string Title { get; internal set; } = string.Empty;

        /// <summary>Pestaña a la que lleva VER.</summary>
        public CommandTab? Tab { get; internal set; }

        /// <summary>Minuto de campaña en que se levantó.</summary>
        public long Raised { get; internal set; }

        /// <summary>Minuto de campaña de la última novedad que se le sumó.</summary>
        public long Updated { get; internal set; }

        /// <summary>Novedades agrupadas en el aviso.</summary>
        public int Count { get; internal set; } = 1;

        /// <summary>Cantidad acumulada (pérdidas).</summary>
        public double Amount { get; internal set; }

        public bool Read { get; internal set; }

        /// <summary>La condición sigue en curso (avisos de estado).</summary>
        public bool Held { get; internal set; }

        /// <summary>Minuto en que cesó la condición; -1 mientras dura o en las novedades.</summary>
        public long ResolvedAt { get; internal set; } = -1;

        /// <summary>Hora de campaña del aviso ("D+0 06:24").</summary>
        public string Stamp { get; internal set; } = string.Empty;

        /// <summary>EN CURSO, RESUELTO D+0 07:10 o ×3 (agrupadas); vacío para una novedad sola.</summary>
        public string State { get; internal set; } = string.Empty;

        public NoticeLevel Level => Kind.Level;

        /// <summary>Destacado en la barra superior hasta leerlo.</summary>
        public bool Urgent => Kind.Urgent && !Read;

        internal long Version;

        internal int Seen;
    }

    /// <summary>
    /// BANDEJA DE AVISOS (0.0.77, C# puro): reúne lo que pide la atención del mando sin ser una alerta crítica. Dos
    /// fuentes: las novedades (autorización concedida, obra terminada y pérdidas, vaciadas de búferes del bus de eventos;
    /// expediente cerrado, leído de la Sección Técnica), que se agrupan por asunto dentro de su ventana, y las sondas del
    /// estado (incidente abierto, plazo de contrato, pliego, propuesta de condecoración, almacén lleno, Sección Técnica
    /// ociosa, obra asequible), que mantienen el aviso EN CURSO mientras dura la condición y lo dan por RESUELTO al cesar. Las clases, sus titulares y su precedencia salen de notices.json. La
    /// bandeja solo lee: no cursa órdenes ni entra en la partida ni en la huella. Sondear sin cambios no asigna memoria.
    /// </summary>
    public sealed class NoticeTrayModel
    {
        public const string Title = "BANDEJA DE AVISOS";

        /// <summary>Avisos que se conservan: al pasar, salen primero los leídos y resueltos más antiguos.</summary>
        public const int MaxRows = 80;

        /// <summary>Claves de serie en caché como mucho (0.0.90).</summary>
        public const int MaxSerialKeys = 256;

        /// <summary>Minutos tras resolverse en que una condición que vuelve reabre su mismo aviso en lugar de abrir otro.</summary>
        public const long ReopenWindow = 60;

        private const string BaseName = "BASE CENTRAL";

        private readonly List<NoticeRow> _rows = new List<NoticeRow>();
        private readonly List<NoticeRow> _view = new List<NoticeRow>();
        private readonly List<string> _drop = new List<string>();
        private readonly Dictionary<int, string> _serialKeys = new Dictionary<int, string>();

        // 0.0.91: titulares, estados, rótulo y cabecera se componen aquí y conservan su cadena si dicen lo mismo; los
        // estáticos (Format, When) usan el suyo y solo asignan la cadena que devuelven.
        private readonly StringBuilder _sb = new StringBuilder(256);
        [ThreadStatic] private static StringBuilder s_sb;
        private readonly HashSet<string> _closedFiles = new HashSet<string>(StringComparer.Ordinal);
        private Dictionary<string, NoticeRow>[] _open = Array.Empty<Dictionary<string, NoticeRow>>();
        private int[] _novelties = Array.Empty<int>();
        private double[] _accumulated = Array.Empty<double>();
        private GameManager _game;
        private GameCatalog _catalog;
        private EventBuffer<UnlockGranted> _unlocks;
        private EventBuffer<UpgradeCompleted> _upgradesDone;
        private StorageState _stores;
        private EventBuffer<ResourceWasted> _waste;
        private UpgradeState _upgrades;
        private EconomyState _economy;
        private ResearchState _research;
        private IncidentState _incidents;
        private ContractState _contracts;
        private HonoursState _honours;
        private PrestigeState _prestige;
        private IntegrityState _integrity;
        private long _scanned = long.MinValue;
        private int _generation;
        private int _serial;
        private int _viewRevision = -1;
        private NoticeFilter _viewFilter;

        public NoticeCatalog Catalog { get; private set; } = NoticeCatalog.Empty;

        /// <summary>Panel abierto.</summary>
        public bool Open { get; private set; }

        public NoticeFilter Filter { get; private set; } = NoticeFilter.All;

        /// <summary>Todos los avisos, del más antiguo al más reciente.</summary>
        public IReadOnlyList<NoticeRow> All => _rows;

        /// <summary>Los avisos del filtro, del más reciente al más antiguo.</summary>
        public IReadOnlyList<NoticeRow> Rows
        {
            get
            {
                if (_viewRevision != Revision || _viewFilter != Filter) BuildView();
                return _view;
            }
        }

        public NoticeRow Selected { get; private set; }

        public int Unread { get; private set; }

        /// <summary>Sin leer y de precedencia INMEDIATA: la barra superior los destaca.</summary>
        public int UrgentUnread { get; private set; }

        public int HeldCount { get; private set; }

        /// <summary>Rótulo del botón de la barra superior ("AVISOS · 3").</summary>
        public string Badge { get; private set; } = "AVISOS";

        /// <summary>"BANDEJA DE AVISOS · 3 SIN LEER · 2 EN CURSO".</summary>
        public string Header { get; private set; } = Title;

        /// <summary>Minuto de campaña de la última lectura.</summary>
        public long Now { get; private set; }

        public int Revision { get; private set; }

        /// <summary>Avisos levantados desde que se enlazó la partida.</summary>
        public int Raised { get; private set; }

        /// <summary>Novedades sumadas a un aviso abierto.</summary>
        public int Coalesced { get; private set; }

        /// <summary>Condiciones que cesaron.</summary>
        public int Resolved { get; private set; }

        /// <summary>Condiciones que volvieron dentro de <see cref="ReopenWindow"/> y reabrieron su aviso.</summary>
        public int Reopened { get; private set; }

        /// <summary>Avisos retirados por el tope o archivados.</summary>
        public int Dropped { get; private set; }

        /// <summary>Barridos de sondas hechos.</summary>
        public long Scans { get; private set; }

        /// <summary>Lee la partida: vacía los búferes de eventos y, con un minuto nuevo de campaña, barre las sondas.</summary>
        public void Refresh(GameManager game)
        {
            if (game == null) return;
            if (!ReferenceEquals(game, _game)) Bind(game);
            if (Catalog.IsEmpty) return;
            long minute = Math.Max(0, game.CurrentTime.TotalSeconds / 60);
            Now = minute;
            DrainEvents();
            if (minute != _scanned)
            {
                _scanned = minute;
                Scan();
            }
        }

        /// <summary>Novedades de una clase recibidas desde que se enlazó la partida (agrupadas o no).</summary>
        public int Novelties(NoticeDefinition kind) => kind != null && kind.Index < _novelties.Length ? _novelties[kind.Index] : 0;

        /// <summary>Cantidad sumada por las novedades de una clase (pérdidas).</summary>
        public double Accumulated(NoticeDefinition kind) => kind != null && kind.Index < _accumulated.Length ? _accumulated[kind.Index] : 0;

        public void Toggle() => SetOpen(!Open);

        public void SetOpen(bool open)
        {
            if (Open == open) return;
            Open = open;
            Revision++;
        }

        public void SetFilter(NoticeFilter filter)
        {
            if (Filter == filter) return;
            Filter = filter;
            Revision++;
        }

        /// <summary>Elige un aviso y lo da por leído.</summary>
        public void Select(NoticeRow row)
        {
            if (row == null || !_rows.Contains(row)) return;
            Selected = row;
            if (!row.Read) row.Read = true;
            Tally();
        }

        /// <summary>VER: da el aviso por leído y devuelve la pestaña a la que lleva.</summary>
        public CommandTab? View(NoticeRow row)
        {
            if (row == null) return null;
            Select(row);
            return row.Tab;
        }

        public int MarkAllRead()
        {
            int n = 0;
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Read) continue;
                _rows[i].Read = true;
                n++;
            }

            if (n > 0) Tally();
            return n;
        }

        /// <summary>ARCHIVAR LEÍDOS: retira los avisos leídos cuya condición ya no está en curso.</summary>
        public int ArchiveRead()
        {
            int n = _rows.RemoveAll(r => r.Read && !r.Held);
            if (n == 0) return 0;
            Dropped += n;
            if (Selected != null && !_rows.Contains(Selected)) Selected = null;
            Tally();
            return n;
        }

        /// <summary>Titular con sus marcas: {name}, {detail}, {n}, {amount}, {unit}, {when}, {left}. Una marca sin valor queda vacía.</summary>
        public static string Format(string template, string name = null, string detail = null, string n = null, string amount = null,
            string unit = null, string when = null, string left = null)
        {
            StringBuilder sb = Shared.Clear();
            AppendFormat(sb, template, name, detail, n, amount, unit, when, left);
            return sb.ToString();
        }

        /// <summary>Hora de campaña de un minuto ("D+1 06:05").</summary>
        public static string When(long minute) => AppendWhen(Shared.Clear(), minute).ToString();

        /// <summary>La hora de <see cref="When"/>, escrita al final de <paramref name="sb"/> sin crear cadenas (0.0.91).</summary>
        public static StringBuilder AppendWhen(StringBuilder sb, long minute)
        {
            long day = Math.Max(0, minute) / 1440;
            long m = Math.Max(0, minute) % 1440;
            TextCompose.AppendInt(sb.Append("D+"), day).Append(' ');
            TextCompose.AppendPadded(sb, m / 60, 2).Append(':');
            return TextCompose.AppendPadded(sb, m % 60, 2);
        }

        private static StringBuilder Shared => s_sb ?? (s_sb = new StringBuilder(256));

        /// <summary>El titular de la fila con sus marcas; conserva su cadena si dice lo mismo (0.0.91: un aviso reabierto).</summary>
        private void SetTitle(NoticeRow r, string template, string name = null, string detail = null, string n = null, string amount = null,
            string unit = null, string when = null, string left = null)
        {
            AppendFormat(_sb, template, name, detail, n, amount, unit, when, left);
            string title = r.Title;
            TextCompose.Commit(_sb, ref title);
            r.Title = title;
        }

        /// <summary>
        /// Lo compuesto en el búfer del modelo como estado de la fila. No se compara con el anterior: cambia siempre de
        /// texto (otra cuenta de novedades u otro minuto de resolución).
        /// </summary>
        private void CommitState(NoticeRow r)
        {
            r.State = _sb.ToString();
            _sb.Clear();
        }

        /// <summary>Cantidad compacta para un titular (1250 → "1250"; 12,5 → "12.5").</summary>
        public static string Number(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return TrendFormat.NoData;
            double a = Math.Abs(v);
            if (a >= 100 || Math.Abs(v - Math.Round(v)) < 1e-9) return Math.Round(v).ToString("0", CultureInfo.InvariantCulture);
            return v.ToString(a >= 10 ? "0.#" : "0.##", CultureInfo.InvariantCulture);
        }

        /// <summary>La obra está ordenable y las existencias cubren el coste del nivel siguiente (sin asignar memoria).</summary>
        public static bool Affordable(UpgradeState upgrades, UpgradeDefinition def, Stockpile wallet)
        {
            if (upgrades == null || def == null || wallet == null || !upgrades.CanOrder(def.Id)) return false;
            double factor = Math.Pow(def.CostGrowth, upgrades.GetLevel(def.Id));
            ItemBundle cost = def.BaseCost;
            for (int i = 0; i < cost.Count; i++)
            {
                double need = Math.Max(0, cost[i].Amount * factor);
                if (double.IsNaN(need) || double.IsInfinity(need)) return false;
                if (wallet.Get(cost[i].Item) + 1e-9 < need) return false;
            }

            return true;
        }

        private void Bind(GameManager game)
        {
            _game = game;
            _rows.Clear();
            _view.Clear();
            Selected = null;
            _scanned = long.MinValue;
            _serial = 0;
            Raised = Coalesced = Resolved = Reopened = Dropped = 0;
            Scans = 0;
            _closedFiles.Clear();
            _catalog = game.Context.Services.TryGet(out GameCatalog gc) ? gc : null;
            Catalog = _catalog != null && _catalog.HasNotices ? _catalog.Notices : NoticeCatalog.Empty;
            _open = new Dictionary<string, NoticeRow>[Catalog.Count];
            for (int i = 0; i < _open.Length; i++) _open[i] = new Dictionary<string, NoticeRow>(StringComparer.Ordinal);
            _novelties = new int[Catalog.Count];
            _accumulated = new double[Catalog.Count];
            game.Context.Services.TryGet(out _upgrades);
            game.Context.Services.TryGet(out _economy);
            game.Context.Services.TryGet(out _research);
            game.Context.Services.TryGet(out _incidents);
            game.Context.Services.TryGet(out _contracts);
            game.Context.Services.TryGet(out _honours);
            game.Context.Services.TryGet(out _prestige);
            game.Context.Services.TryGet(out _integrity);
            game.Context.Services.TryGet(out _stores);
            _unlocks = null;
            _upgradesDone = null;
            _waste = null;
            if (!Catalog.IsEmpty)
            {
                EventBus bus = game.Context.Events;
                if (Catalog.OfSource(NoticeSources.Unlock) != null) _unlocks = bus.CreateBuffer<UnlockGranted>(128);
                if (Catalog.OfSource(NoticeSources.UpgradeDone) != null) _upgradesDone = bus.CreateBuffer<UpgradeCompleted>(64);
                if (Catalog.OfSource(NoticeSources.Waste) != null) _waste = bus.CreateBuffer<ResourceWasted>(256);
                Now = Math.Max(0, game.CurrentTime.TotalSeconds / 60);
                if (_research != null && _research.Configured)
                {
                    // Los expedientes ya cerrados al enlazar son historia de la campaña, no novedades.
                    for (int i = 0; i < _research.Files.Count; i++)
                    {
                        if (_research.Files[i].Closed) _closedFiles.Add(_research.Files[i].Id);
                    }
                }
            }

            Tally();
        }

        private void DrainEvents()
        {
            if (_unlocks != null && _unlocks.Count > 0)
            {
                NoticeDefinition kind = Catalog.OfSource(NoticeSources.Unlock);
                while (_unlocks.TryDequeue(out UnlockGranted e))
                {
                    NoticeRow r = Raise(kind, e.UnlockId ?? string.Empty, 0);
                    SetTitle(r, kind.Title, e.Name, KindLabel(e.Kind));
                    r.Tab = TabOfUnlock(e.UnlockId) ?? InstructionModel.TabOf(kind.Tab);
                }

                Tally();
            }

            if (_upgradesDone != null && _upgradesDone.Count > 0)
            {
                NoticeDefinition kind = Catalog.OfSource(NoticeSources.UpgradeDone);
                while (_upgradesDone.TryDequeue(out UpgradeCompleted e))
                {
                    string name = _upgrades != null && _upgrades.Definitions.TryGet(e.UpgradeId, out UpgradeDefinition def) ? def.Name : e.UpgradeId;
                    NoticeRow r = Raise(kind, e.UpgradeId ?? string.Empty, 0);
                    SetTitle(r, kind.Title, name, null, e.Level.ToString(CultureInfo.InvariantCulture));
                }

                Tally();
            }

            if (_waste != null && _waste.Count > 0)
            {
                NoticeDefinition kind = Catalog.OfSource(NoticeSources.Waste);
                while (_waste.TryDequeue(out ResourceWasted e))
                {
                    if (!(e.Amount > 1e-9)) continue;
                    string subject = (e.ItemKey ?? string.Empty) + "|" + (e.Cause ?? string.Empty);
                    NoticeRow r = Raise(kind, subject, e.Amount);
                    ItemLabel(e.ItemKey, out string name, out string unit);
                    SetTitle(r, kind.Title, name, e.Cause, null, Number(r.Amount), unit);
                }

                Tally();
            }
        }

        private void Scan()
        {
            Scans++;
            bool changed = false;
            changed |= ScanStorage();
            changed |= ScanUpgrades();
            changed |= ScanResearch();
            changed |= ScanIncidents();
            changed |= ScanOffers();
            changed |= ScanDue();
            changed |= ScanProposals();
            changed |= ScanRegroup();
            changed |= ScanIntegrity();
            if (changed) Tally();
        }

        private bool ScanUpgrades()
        {
            NoticeDefinition kind = Catalog.OfSource(NoticeSources.UpgradeReady);
            if (kind == null || _upgrades == null || _economy == null) return false;
            int gen = ++_generation;
            bool changed = false;
            foreach (UpgradeDefinition def in _upgrades.Definitions)
            {
                if (!_upgrades.IsOffered(def) || !Affordable(_upgrades, def, _economy.Base)) continue;
                int level = _upgrades.GetLevel(def.Id);
                NoticeRow r = Hold(kind, def.Id, gen, out bool created);
                if (created || r.Version != level)
                {
                    r.Version = level;
                    SetTitle(r, kind.Title, def.Name, null, (level + 1).ToString(CultureInfo.InvariantCulture));
                    changed = true;
                }

                changed |= created;
            }

            return ResolveStale(kind, gen) | changed;
        }

        private bool ScanResearch()
        {
            NoticeDefinition kind = Catalog.OfSource(NoticeSources.ResearchIdle);
            NoticeDefinition closedKind = Catalog.OfSource(NoticeSources.ResearchClosed);
            ResearchState s = _research;
            if (s == null || !s.Configured) return false;
            bool changed = false;
            if (closedKind != null)
            {
                for (int i = 0; i < s.Files.Count; i++)
                {
                    ResearchFile f = s.Files[i];
                    if (!f.Closed || !_closedFiles.Add(f.Id)) continue;
                    NoticeRow r = Raise(closedKind, f.Id, 0);
                    SetTitle(r, closedKind.Title, f.Title);
                    changed = true;
                }
            }

            if (kind == null) return changed;
            int gen = ++_generation;
            if (s.Started && s.Studying == null && s.Analysts > 0)
            {
                int available = 0;
                for (int i = 0; i < s.Files.Count; i++)
                {
                    if (s.StatusOf(s.Files[i]) == ResearchStatus.Available) available++;
                }

                if (available > 0)
                {
                    NoticeRow r = Hold(kind, "idle", gen, out bool created);
                    if (created || r.Version != available)
                    {
                        r.Version = available;
                        SetTitle(r, kind.Title, null, null, available.ToString(CultureInfo.InvariantCulture));
                        changed = true;
                    }
                }
            }

            return ResolveStale(kind, gen) | changed;
        }

        private bool ScanIncidents()
        {
            NoticeDefinition kind = Catalog.OfSource(NoticeSources.IncidentOpen);
            IncidentState s = _incidents;
            if (kind == null || s == null || !s.Configured) return false;
            int gen = ++_generation;
            bool changed = false;
            for (int i = 0; i < s.Open.Count; i++)
            {
                OpenIncident o = s.Open[i];
                NoticeRow r = Hold(kind, Key(o.Serial), gen, out bool created);
                if (created || r.Version != o.Deadline)
                {
                    r.Version = o.Deadline;
                    SetTitle(r, kind.Title, o.Definition.Name, o.Code, null, null, null, When(o.Deadline));
                    changed = true;
                }
            }

            return ResolveStale(kind, gen) | changed;
        }

        private bool ScanOffers()
        {
            NoticeDefinition kind = Catalog.OfSource(NoticeSources.ContractOffer);
            ContractState s = _contracts;
            if (kind == null || s == null || !s.Configured) return false;
            int gen = ++_generation;
            bool changed = false;
            for (int i = 0; i < s.Offers.Count; i++)
            {
                ContractOffer o = s.Offers[i];
                NoticeRow r = Hold(kind, o.Id, gen, out bool created);
                if (created || r.Version != o.ExpiresAt)
                {
                    r.Version = o.ExpiresAt;
                    SetTitle(r, kind.Title, o.Definition.Name, null, null, ContractState.Number(o.Amount), o.Definition.Label, When(o.ExpiresAt));
                    changed = true;
                }
            }

            return ResolveStale(kind, gen) | changed;
        }

        private bool ScanDue()
        {
            NoticeDefinition kind = Catalog.OfSource(NoticeSources.ContractDue);
            ContractState s = _contracts;
            if (kind == null || s == null || !s.Configured) return false;
            int gen = ++_generation;
            bool changed = false;
            long lead = kind.Lead * 60L;
            for (int i = 0; i < s.Active.Count; i++)
            {
                ContractRun run = s.Active[i];
                if (run.Definition.Goal == ContractGoal.Limit || run.Amount <= 0 || run.Progress + 1e-9 >= run.Amount) continue;
                long left = run.Deadline - Now;
                if (left < 0 || left > lead) continue;
                long hours = (left + 59) / 60;
                long percent = (long)Math.Floor(Math.Max(0, Math.Min(1, run.Progress / run.Amount)) * 100);
                long version = hours * 1000 + percent;
                NoticeRow r = Hold(kind, Key(run.Serial), gen, out bool created);
                if (created || r.Version != version)
                {
                    r.Version = version;
                    SetTitle(r, kind.Title, run.Definition.Name, null, percent.ToString(CultureInfo.InvariantCulture), null, null, null,
                        hours.ToString(CultureInfo.InvariantCulture));
                    changed = true;
                }
            }

            return ResolveStale(kind, gen) | changed;
        }

        /// <summary>
        /// Punto culminante (0.0.88): en curso mientras la campaña siga bajo su máximo con el repliegue recomendado; la cifra
        /// de la valoración se actualiza en el mismo aviso y queda RESUELTO si la campaña recupera su máximo.
        /// </summary>
        private bool ScanRegroup()
        {
            NoticeDefinition kind = Catalog.OfSource(NoticeSources.RegroupAdvised);
            PrestigeState s = _prestige;
            if (kind == null || s == null || !s.Configured) return false;
            int gen = ++_generation;
            bool changed = false;
            if (s.Culminated && s.Authorized)
            {
                int earned = s.Earned;
                NoticeRow r = Hold(kind, Key(s.Campaign), gen, out bool created);
                if (created || r.Version != earned)
                {
                    r.Version = earned;
                    SetTitle(r, kind.Title, null, "MÁXIMO " + s.PeakEarned + " A LAS " + PrestigeState.Clock(s.PeakAt), earned.ToString(CultureInfo.InvariantCulture));
                    changed = true;
                }
            }

            return ResolveStale(kind, gen) | changed;
        }

        /// <summary>
        /// Falta de integridad (0.0.89): en curso mientras la última inspección horaria tenga faltas, con su hora, el recuento
        /// y la primera constancia; queda RESUELTO con la primera inspección sin faltas.
        /// </summary>
        private bool ScanIntegrity()
        {
            NoticeDefinition kind = Catalog.OfSource(NoticeSources.IntegrityFault);
            IntegrityState s = _integrity;
            if (kind == null || s == null) return false;
            int gen = ++_generation;
            bool changed = false;
            Core.Diagnostics.IntegrityInspection last = s.Last;
            if (last != null && !last.Clean)
            {
                NoticeRow r = Hold(kind, Key(0), gen, out bool created);
                if (created || r.Version != s.LastAt)
                {
                    r.Version = s.LastAt;
                    string detail = last.Findings.Count > 0 ? last.Findings[0].ToUpperInvariant() : string.Empty;
                    SetTitle(r, kind.Title, null, detail, last.Faults.ToString(CultureInfo.InvariantCulture), null, null, IntegrityClock(s.LastAt));
                    changed = true;
                }
            }

            return ResolveStale(kind, gen) | changed;
        }

        /// <summary>"D+n HH:MM" del minuto de campaña de la inspección.</summary>
        private static string IntegrityClock(long minute) => Progression.Prestige.PrestigeState.Clock(minute);

        private bool ScanProposals()
        {
            NoticeDefinition kind = Catalog.OfSource(NoticeSources.HonourProposal);
            HonoursState s = _honours;
            if (kind == null || s == null || !s.Configured) return false;
            int gen = ++_generation;
            bool changed = false;
            for (int i = 0; i < s.Proposals.Count; i++)
            {
                HonourProposal p = s.Proposals[i];
                if (p.Held) continue;
                NoticeRow r = Hold(kind, Key(p.Id), gen, out bool created);
                if (created)
                {
                    SetTitle(r, kind.Title, p.Medal.Name, p.Name);
                    changed = true;
                }
            }

            return ResolveStale(kind, gen) | changed;
        }

        /// <summary>
        /// Almacén lleno: la misma alerta que lleva la vigilancia de almacenes (tope al 100 %, se retira por debajo del 97 %),
        /// por artículo y por depósito en cada ubicación con almacenes.
        /// </summary>
        private bool ScanStorage()
        {
            NoticeDefinition kind = Catalog.OfSource(NoticeSources.StorageFull);
            StorageState s = _stores;
            if (kind == null || s == null) return false;
            int gen = ++_generation;
            bool changed = false;
            IReadOnlyList<StorageLayout> layouts = s.Layouts;
            for (int l = 0; l < layouts.Count; l++)
            {
                StorageLayout layout = layouts[l];
                Stockpile stock = layout.Stock;
                IReadOnlyList<Facility> facilities = layout.Facilities;
                for (int f = 0; f < facilities.Count; f++)
                {
                    Facility fac = facilities[f];
                    if (fac.Unlimited) continue;
                    string key = StorageState.FacilityKey(fac);
                    if (s.AlertOf(key) != FillAlert.Full) continue;
                    NoticeRow r = Hold(kind, key, gen, out bool created);
                    if (!created) continue;
                    SetTitle(r, kind.Title, fac.Name, LocationName(stock.LocationId), Percent(fac.Fill));
                    changed = true;
                }

                ItemCatalog items = stock.Catalog;
                for (int i = 0; i < items.Count; i++)
                {
                    var item = new ItemId(i);
                    double ceiling = stock.Ceiling(item);
                    if (ceiling <= 0 || ceiling >= 1e100) continue;
                    string key = StorageState.ItemKey(stock, item);
                    if (s.AlertOf(key) != FillAlert.Full) continue;
                    NoticeRow r = Hold(kind, key, gen, out bool created);
                    if (!created) continue;
                    SetTitle(r, kind.Title, items[item].Name, LocationName(stock.LocationId), Percent(stock.Get(item) / ceiling));
                    changed = true;
                }
            }

            return ResolveStale(kind, gen) | changed;
        }

        private static string Percent(double fill) => Math.Round(Math.Max(0, fill) * 100).ToString("0", CultureInfo.InvariantCulture);

        /// <summary>Novedad: se suma al aviso abierto del mismo asunto dentro de la ventana de agrupación, o abre uno nuevo.</summary>
        private NoticeRow Raise(NoticeDefinition kind, string subject, double amount)
        {
            Dictionary<string, NoticeRow> open = _open[kind.Index];
            _novelties[kind.Index]++;
            _accumulated[kind.Index] += amount;
            if (kind.Coalesce > 0 && open.TryGetValue(subject, out NoticeRow r) && _rows.Contains(r) && Now - r.Raised <= kind.Coalesce)
            {
                r.Count++;
                r.Amount += amount;
                r.Updated = Now;
                r.Read = false;
                TextCompose.AppendInt(_sb.Append('×'), r.Count);
                CommitState(r);
                Coalesced++;
                Touch(r);
                return r;
            }

            r = NewRow(kind, subject);
            r.Amount = amount;
            if (kind.Coalesce > 0) open[subject] = r;
            return r;
        }

        /// <summary>Condición en curso: la mantiene (marcada en este barrido) o abre su aviso.</summary>
        private NoticeRow Hold(NoticeDefinition kind, string subject, int gen, out bool created)
        {
            Dictionary<string, NoticeRow> open = _open[kind.Index];
            if (open.TryGetValue(subject, out NoticeRow r))
            {
                r.Seen = gen;
                created = false;
                return r;
            }

            r = Reopen(kind, subject) ?? NewRow(kind, subject);
            r.Held = true;
            r.Seen = gen;
            r.State = "EN CURSO";
            open[subject] = r;
            created = true;
            return r;
        }

        /// <summary>El aviso de la misma condición resuelta hace menos de <see cref="ReopenWindow"/> minutos, reabierto.</summary>
        private NoticeRow Reopen(NoticeDefinition kind, string subject)
        {
            for (int i = _rows.Count - 1; i >= 0; i--)
            {
                NoticeRow r = _rows[i];
                if (!ReferenceEquals(r.Kind, kind) || r.Held || r.ResolvedAt < 0 || !string.Equals(r.Subject, subject, StringComparison.Ordinal)) continue;
                if (Now - r.ResolvedAt > ReopenWindow) return null;
                r.ResolvedAt = -1;
                r.Count++;
                r.Updated = Now;
                Reopened++;
                return r;
            }

            return null;
        }

        private bool ResolveStale(NoticeDefinition kind, int gen)
        {
            Dictionary<string, NoticeRow> open = _open[kind.Index];
            if (open.Count == 0) return false;
            _drop.Clear();
            foreach (KeyValuePair<string, NoticeRow> pair in open)
            {
                if (pair.Value.Seen != gen) _drop.Add(pair.Key);
            }

            for (int i = 0; i < _drop.Count; i++) ResolveOne(kind, _drop[i]);
            return _drop.Count > 0;
        }

        private void ResolveOne(NoticeDefinition kind, string subject)
        {
            Dictionary<string, NoticeRow> open = _open[kind.Index];
            if (!open.TryGetValue(subject, out NoticeRow r)) return;
            open.Remove(subject);
            if (!r.Held) return;
            r.Held = false;
            r.ResolvedAt = Now;
            AppendWhen(_sb.Append("RESUELTO "), Now);
            CommitState(r);
            Resolved++;
            Touch(r);
        }

        private NoticeRow NewRow(NoticeDefinition kind, string subject)
        {
            var r = new NoticeRow
            {
                Serial = ++_serial,
                Kind = kind,
                Subject = subject,
                Tab = InstructionModel.TabOf(kind.Tab),
                Raised = Now,
                Updated = Now,
                Stamp = When(Now),
            };
            _rows.Add(r);
            Raised++;
            Trim();
            return r;
        }

        private void Touch(NoticeRow r)
        {
            // La revisión sube en Tally; aquí solo se mantiene el orden por novedad.
            r.Updated = Math.Max(r.Updated, Now);
        }

        private void Trim()
        {
            while (_rows.Count > MaxRows)
            {
                int victim = -1;
                for (int i = 0; i < _rows.Count && victim < 0; i++)
                {
                    if (_rows[i].Read && !_rows[i].Held) victim = i;
                }

                for (int i = 0; i < _rows.Count && victim < 0; i++)
                {
                    if (!_rows[i].Held) victim = i;
                }

                if (victim < 0) victim = 0;
                NoticeRow r = _rows[victim];
                _rows.RemoveAt(victim);
                if (_open.Length > r.Kind.Index && _open[r.Kind.Index].TryGetValue(r.Subject, out NoticeRow o) && ReferenceEquals(o, r))
                {
                    _open[r.Kind.Index].Remove(r.Subject);
                }

                if (ReferenceEquals(Selected, r)) Selected = null;
                Dropped++;
            }
        }

        private void Tally()
        {
            int unread = 0, urgent = 0, held = 0;
            for (int i = 0; i < _rows.Count; i++)
            {
                NoticeRow r = _rows[i];
                if (!r.Read) unread++;
                if (r.Urgent) urgent++;
                if (r.Held) held++;
            }

            if (unread != Unread || urgent != UrgentUnread || held != HeldCount || Header.Length == Title.Length)
            {
                Unread = unread;
                UrgentUnread = urgent;
                HeldCount = held;
                if (unread > 0)
                {
                    TextCompose.AppendInt(_sb.Append("AVISOS · "), unread);
                    string badge = Badge;
                    TextCompose.Commit(_sb, ref badge);
                    Badge = badge;
                }
                else
                {
                    Badge = "AVISOS";
                }

                _sb.Append(Title).Append(" · ");
                if (unread == 0) _sb.Append("SIN AVISOS POR LEER");
                else TextCompose.AppendInt(_sb, unread).Append(" SIN LEER");
                _sb.Append(" · ");
                if (held == 0) _sb.Append("NINGUNO EN CURSO");
                else TextCompose.AppendInt(_sb, held).Append(" EN CURSO");
                string header = Header;
                TextCompose.Commit(_sb, ref header);
                Header = header;
            }

            Revision++;
        }

        private void BuildView()
        {
            _viewRevision = Revision;
            _viewFilter = Filter;
            _view.Clear();
            for (int i = _rows.Count - 1; i >= 0; i--)
            {
                NoticeRow r = _rows[i];
                if (Filter == NoticeFilter.Unread && r.Read) continue;
                if (Filter == NoticeFilter.Held && !r.Held) continue;
                _view.Add(r);
            }

            _view.Sort((a, b) => a.Updated != b.Updated ? b.Updated.CompareTo(a.Updated) : b.Serial.CompareTo(a.Serial));
        }

        private string Key(int serial)
        {
            if (!_serialKeys.TryGetValue(serial, out string key))
            {
                // 0.0.90: la caché sobrevive a repliegues y cargas; se vacía al llenarse para no crecer en sesiones largas.
                if (_serialKeys.Count >= MaxSerialKeys) _serialKeys.Clear();
                key = serial.ToString(CultureInfo.InvariantCulture);
                _serialKeys[serial] = key;
            }

            return key;
        }

        private static string KindLabel(string kind)
        {
            switch (kind)
            {
                case "Feature": return "FUNCIÓN";
                case "Upgrade": return "OBRA";
                case "Recipe": return "RECETA";
                case "Vehicle": return "VEHÍCULO";
                case "Sector": return "SECTOR";
                case "Order": return "ORDEN";
                default: return kind ?? string.Empty;
            }
        }

        private static CommandTab? TabOfUnlock(string unlockId)
        {
            if (string.IsNullOrEmpty(unlockId)) return null;
            IReadOnlyList<TabInfo> tabs = HelpModel.TabSource.Tabs;
            for (int i = 0; i < tabs.Count; i++)
            {
                if (tabs[i].UnlockId == unlockId) return tabs[i].Tab;
            }

            return null;
        }

        private void ItemLabel(string key, out string name, out string unit)
        {
            name = key ?? string.Empty;
            unit = string.Empty;
            if (_economy == null || string.IsNullOrEmpty(key) || !_economy.Catalog.TryGet(key, out ItemId id)) return;
            ItemDefinition d = _economy.Catalog[id];
            name = d.Name;
            unit = d.Unit;
        }

        private string LocationName(string location)
        {
            if (string.IsNullOrEmpty(location) || location == EconomyState.BaseLocationId) return BaseName;
            string id = location.StartsWith("loc.", StringComparison.Ordinal) ? location.Substring(4) : location;
            if (_catalog != null)
            {
                if (_catalog.Depots.TryGet(id, out DepotDefinition depot)) return depot.Name;
                if (_catalog.Sectors.TryGet(id, out SectorDefinition sector)) return sector.Name;
            }

            return id.ToUpperInvariant();
        }

        private static bool Token(string template, int start, int length, string token)
            => length == token.Length && string.CompareOrdinal(template, start, token, 0, length) == 0;

        private static void AppendFormat(StringBuilder sb, string template, string name, string detail, string n, string amount, string unit,
            string when, string left)
        {
            int i = 0;
            while (i < template.Length)
            {
                char c = template[i];
                if (c != '{')
                {
                    sb.Append(c);
                    i++;
                    continue;
                }

                int close = template.IndexOf('}', i + 1);
                if (close < 0)
                {
                    sb.Append(template, i, template.Length - i);
                    return;
                }

                // 0.0.91: la marca se compara en el propio titular, sin recortarla en una cadena nueva.
                int start = i + 1, length = close - start;
                if (Token(template, start, length, "name")) sb.Append(name);
                else if (Token(template, start, length, "detail")) sb.Append(detail);
                else if (Token(template, start, length, "n")) sb.Append(n);
                else if (Token(template, start, length, "amount")) sb.Append(amount);
                else if (Token(template, start, length, "unit")) sb.Append(unit);
                else if (Token(template, start, length, "when")) sb.Append(when);
                else if (Token(template, start, length, "left")) sb.Append(left);
                i = close + 1;
            }
        }
    }
}
