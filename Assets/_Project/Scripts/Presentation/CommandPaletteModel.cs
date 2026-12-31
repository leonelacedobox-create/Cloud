using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Manual;
using Retaguardia.Progression.Contracts;
using Retaguardia.Progression.Executive;
using Retaguardia.Progression.Research;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem.Settings;

namespace Retaguardia.Presentation
{
    /// <summary>Una fila de la paleta: una orden de consola o una orden de partida sobre un asunto concreto.</summary>
    public sealed class PaletteRow
    {
        internal PaletteRow(PaletteDefinition entry, string subject)
        {
            Entry = entry;
            Subject = subject ?? string.Empty;
        }

        public PaletteDefinition Entry { get; }

        public PaletteKind Kind => Entry.Kind;

        /// <summary>Asunto de la orden de partida (obra, receta, expediente, contrato, orden ejecutiva); vacío en las de consola.</summary>
        public string Subject { get; }

        public string Title { get; internal set; } = string.Empty;

        public string Section => Entry.Section;

        public string Description => Entry.Description;

        /// <summary>Tecla vigente de la orden de consola ("F2", "ESPACIO"); vacía si no tiene.</summary>
        public string Shortcut { get; internal set; } = string.Empty;

        public bool Available { get; internal set; }

        /// <summary>Por qué no se puede cursar ahora; vacío si se puede.</summary>
        public string Reason { get; internal set; } = string.Empty;

        public ShortcutAction Action { get; internal set; }

        public CommandTab Tab { get; internal set; }

        /// <summary>Puntuación de la última búsqueda.</summary>
        public int Score { get; internal set; }

        /// <summary>Entre las últimas órdenes cursadas desde la paleta.</summary>
        public bool Recent { get; internal set; }

        /// <summary>Rótulo, sección y palabras de búsqueda, plegados y separados por espacios.</summary>
        internal string Folded = string.Empty;

        internal int[] Starts = Array.Empty<int>();

        internal int[] Lengths = Array.Empty<int>();

        /// <summary>Las primeras <see cref="TitleWords"/> palabras son del rótulo.</summary>
        internal int TitleWords;

        internal int Generation;

        internal long Version = long.MinValue;

        internal int RecentRank = -1;
    }

    /// <summary>Qué ha resultado de cursar una fila.</summary>
    public enum PaletteOutcomeKind
    {
        None,

        /// <summary>Orden de consola: la ejecuta la consola, como su atajo.</summary>
        Console,

        /// <summary>Orden de partida encolada en el núcleo.</summary>
        Order,

        /// <summary>No se cursa: la fila no está disponible.</summary>
        Refused,
    }

    public readonly struct PaletteOutcome
    {
        public PaletteOutcome(PaletteOutcomeKind kind, PaletteRow row, ISimCommand command)
        {
            Kind = kind;
            Row = row;
            Command = command;
        }

        public PaletteOutcomeKind Kind { get; }

        public PaletteRow Row { get; }

        public ShortcutAction Action => Row != null ? Row.Action : ShortcutAction.Tab;

        public CommandTab Tab => Row != null ? Row.Tab : CommandTab.Command;

        /// <summary>La orden encolada, si es de partida.</summary>
        public ISimCommand Command { get; }
    }

    /// <summary>
    /// Paleta de órdenes (0.0.78): busca, sin acentos y por comienzo de palabra, entre las órdenes de consola de
    /// palette.json y las órdenes de partida que el estado de la campaña permite (obras ofrecidas, puestos manuales
    /// autorizados, expedientes disponibles, contratos del pliego, órdenes ejecutivas autorizadas) y las cursa por la misma
    /// vía que sus paneles. La búsqueda no asigna memoria por pulsación; la disponibilidad se revisa cada minuto de campaña
    /// mientras está abierta. Solo lee la partida y encola órdenes: no altera su huella por sí misma.
    /// </summary>
    public sealed class CommandPaletteModel
    {
        public const string Title = "PALETA DE ÓRDENES";

        public const int MaxResults = 40;

        public const int MaxRecent = 8;

        public const int MaxQuery = 64;

        private const int MaxQueryWords = 8;

        private readonly List<PaletteRow> _console = new List<PaletteRow>();
        private readonly List<PaletteRow> _all = new List<PaletteRow>();
        private readonly List<PaletteRow> _results = new List<PaletteRow>(MaxResults + 1);
        private readonly List<PaletteRow> _recent = new List<PaletteRow>();
        private Dictionary<string, PaletteRow>[] _families = Array.Empty<Dictionary<string, PaletteRow>>();
        private readonly char[] _query = new char[MaxQuery];
        private readonly int[] _qStarts = new int[MaxQueryWords];
        private readonly int[] _qLengths = new int[MaxQueryWords];
        private readonly RowComparer _comparer = new RowComparer();
        private int _queryLength;
        private int _qWords;
        private GameManager _game;
        private PaletteCatalog _catalog = PaletteCatalog.Empty;
        private int _settingsRevision = int.MinValue;
        private long _scannedMinute = long.MinValue;
        private int _generation;
        private ISimCommand _pending;
        private PaletteRow _pendingRow;
        private long _pendingTick;

        public bool Open { get; private set; }

        /// <summary>Texto buscado, tal como lo escribe el mando.</summary>
        public string Query { get; private set; } = string.Empty;

        /// <summary>Filas que casan con la búsqueda, de más a menos pertinente (hasta <see cref="MaxResults"/>).</summary>
        public IReadOnlyList<PaletteRow> Results => _results;

        /// <summary>Todas las filas vigentes: órdenes de consola y órdenes de partida posibles.</summary>
        public IReadOnlyList<PaletteRow> All => _all;

        public IReadOnlyList<PaletteRow> Recent => _recent;

        /// <summary>Índice de la fila señalada en <see cref="Results"/>; -1 si no hay resultados.</summary>
        public int Selected { get; private set; } = -1;

        public PaletteRow SelectedRow => Selected >= 0 && Selected < _results.Count ? _results[Selected] : null;

        /// <summary>Parte de la última orden cursada ("OBRA ORDENADA: ...", "DENEGADA: ...").</summary>
        public string Feedback { get; private set; } = string.Empty;

        /// <summary>Si la última orden se aplicó; falso si se denegó o no se cursó.</summary>
        public bool FeedbackOk { get; private set; }

        /// <summary>Hay una orden de partida encolada que aún no ha aplicado el núcleo.</summary>
        public bool Waiting => _pending != null;

        public int AvailableCount { get; private set; }

        /// <summary>Filas que casan con la búsqueda, también las que no caben en <see cref="Results"/>.</summary>
        public int Matches { get; private set; }

        /// <summary>Sube con cada cambio visible (búsqueda, selección, disponibilidad, parte).</summary>
        public int Revision { get; private set; }

        public long Searches { get; private set; }

        public long Scans { get; private set; }

        public long Issued { get; private set; }

        public long Applied { get; private set; }

        public long Denied { get; private set; }

        public long Refused { get; private set; }

        public string Header
        {
            get
            {
                if (_all.Count == 0) return Title + " · SIN ÓRDENES";
                return Title + " · " + Matches.ToString(CultureInfo.InvariantCulture) + " DE "
                    + _all.Count.ToString(CultureInfo.InvariantCulture) + " · " + AvailableCount.ToString(CultureInfo.InvariantCulture)
                    + " DISPONIBLES";
            }
        }

        /// <summary>Abre la paleta con la búsqueda vacía y revisa la disponibilidad al momento.</summary>
        public void Show(GameManager game, CommandSettings settings)
        {
            Open = true;
            _scannedMinute = long.MinValue;
            Refresh(game, settings);
            SetQuery(string.Empty);
        }

        public void Hide()
        {
            if (!Open) return;
            Open = false;
            Revision++;
        }

        public void Toggle(GameManager game, CommandSettings settings)
        {
            if (Open) Hide();
            else Show(game, settings);
        }

        /// <summary>
        /// Cada cuadro: recoge el resultado de la orden encolada y, abierta, revisa las filas cuando cambia el minuto de
        /// campaña o los ajustes de teclas. Sin minuto nuevo no asigna memoria.
        /// </summary>
        public void Refresh(GameManager game, CommandSettings settings)
        {
            if (game == null) return;
            if (!ReferenceEquals(game, _game)) Bind(game);
            if (_pending != null && game.CurrentTick > _pendingTick) Collect();
            if (!Open) return;
            bool dirty = false;
            if (settings != null && settings.Revision != _settingsRevision)
            {
                _settingsRevision = settings.Revision;
                Keys(settings);
                dirty = true;
            }

            long minute = (long)Math.Floor(game.CurrentTime.TotalSeconds / 60.0);
            if (minute != _scannedMinute)
            {
                _scannedMinute = minute;
                Scan(game);
                dirty = true;
            }

            if (dirty) Search(true);
        }

        /// <summary>Nueva búsqueda: pliega el texto a un búfer propio y vuelve a puntuar las filas sin asignar memoria.</summary>
        public void SetQuery(string text)
        {
            text = text ?? string.Empty;
            if (!string.Equals(text, Query, StringComparison.Ordinal)) Query = text;
            _queryLength = 0;
            for (int i = 0; i < text.Length && _queryLength < MaxQuery; i++) _query[_queryLength++] = TextFold.Fold(text[i]);
            _qWords = 0;
            int k = 0;
            while (k < _queryLength && _qWords < MaxQueryWords)
            {
                while (k < _queryLength && !TextFold.IsWordChar(_query[k])) k++;
                int start = k;
                while (k < _queryLength && TextFold.IsWordChar(_query[k])) k++;
                if (k > start)
                {
                    _qStarts[_qWords] = start;
                    _qLengths[_qWords] = k - start;
                    _qWords++;
                }
            }

            Search(false);
        }

        public void Move(int delta)
        {
            if (_results.Count == 0)
            {
                Selected = -1;
                return;
            }

            int n = _results.Count;
            Selected = ((Selected < 0 ? 0 : Selected) + delta % n + n) % n;
            Revision++;
        }

        public void Select(int index)
        {
            int next = index >= 0 && index < _results.Count ? index : -1;
            if (next == Selected) return;
            Selected = next;
            Revision++;
        }

        /// <summary>Cursa la fila señalada.</summary>
        public PaletteOutcome Execute(GameManager game) => Execute(game, SelectedRow);

        /// <summary>
        /// Cursa una fila: las de consola las devuelve para que la consola las ejecute como su atajo y cierra la paleta; las
        /// de partida las encola en el núcleo por la misma orden que su panel y dejan la paleta abierta con el parte.
        /// </summary>
        public PaletteOutcome Execute(GameManager game, PaletteRow row)
        {
            if (row == null) return new PaletteOutcome(PaletteOutcomeKind.None, null, null);
            if (row.Kind == PaletteKind.Console)
            {
                Remember(row);
                Hide();
                return new PaletteOutcome(PaletteOutcomeKind.Console, row, null);
            }

            if (!row.Available || game == null || game.State != GameState.Running)
            {
                Refused++;
                Report("NO DISPONIBLE: " + (row.Reason.Length > 0 ? row.Reason : row.Title), false);
                return new PaletteOutcome(PaletteOutcomeKind.Refused, row, null);
            }

            ISimCommand command = CommandFor(row);
            if (command == null)
            {
                Refused++;
                Report("NO DISPONIBLE: " + row.Title, false);
                return new PaletteOutcome(PaletteOutcomeKind.Refused, row, null);
            }

            if (_pending != null) Collect();
            game.Enqueue(command);
            Issued++;
            _pending = command;
            _pendingRow = row;
            _pendingTick = game.CurrentTick;
            Remember(row);
            Report(game.IsPaused ? "ORDEN EN COLA · SE APLICA AL REANUDAR EL RELOJ: " + row.Title : "ORDEN CURSADA: " + row.Title, true);
            return new PaletteOutcome(PaletteOutcomeKind.Order, row, command);
        }

        /// <summary>La orden de partida que corresponde a una fila, sin encolarla (la usa el escenario para su gemela).</summary>
        public static ISimCommand CommandFor(PaletteRow row)
        {
            if (row == null || row.Kind != PaletteKind.Order) return null;
            switch (row.Entry.Family)
            {
                case PaletteFamilies.Upgrade: return new PurchaseUpgradeCommand(row.Subject);
                case PaletteFamilies.Manual: return new ManualOrderCommand(row.Subject, row.Entry.Amount);
                case PaletteFamilies.Research: return new OpenResearchCommand(row.Subject);
                case PaletteFamilies.Contract: return new AcceptContractCommand(row.Subject);
                case PaletteFamilies.Executive: return new ExecutiveOrderCommand(row.Subject, ExecutiveAction.Issue);
                default: return null;
            }
        }

        /// <summary>Si la orden ya aplicada surtió efecto, y su parte.</summary>
        public static bool Outcome(ISimCommand command, out string detail)
        {
            switch (command)
            {
                case PurchaseUpgradeCommand c:
                    detail = c.Succeeded ? "NIVEL " + c.NewLevel.ToString(CultureInfo.InvariantCulture) : UpgradeLabel(c.Status);
                    return c.Succeeded;
                case ManualOrderCommand c:
                    detail = c.Status == OrderStatus.Accepted ? c.Accepted.ToString(CultureInfo.InvariantCulture) + " CICLO(S) A LA COLA" : ManualLabel(c.Status);
                    return c.Status == OrderStatus.Accepted;
                case OpenResearchCommand c:
                    detail = c.Detail;
                    return c.Result == ResearchResult.Ok;
                case AcceptContractCommand c:
                    detail = c.Detail;
                    return c.Result == ContractResult.Ok;
                case ExecutiveOrderCommand c:
                    detail = c.Detail;
                    return c.Result == ExecutiveResult.Ok;
                default:
                    detail = string.Empty;
                    return false;
            }
        }

        // ---------------------------------------------------------------- Búsqueda

        /// <param name="keep">Conserva la fila señalada si sigue en los resultados (revisión por minuto, no búsqueda nueva).</param>
        private void Search(bool keep)
        {
            Searches++;
            PaletteRow selected = keep ? SelectedRow : null;
            _results.Clear();
            int matches = 0;
            for (int i = 0; i < _all.Count; i++)
            {
                PaletteRow r = _all[i];
                int score = Score(r);
                if (score < 0) continue;
                r.Score = score;
                matches++;
                // Inserción ordenada acotada a los MaxResults primeros: sin delegados ni memoria nueva por pulsación.
                int n = _results.Count;
                if (n == MaxResults && _comparer.Compare(r, _results[n - 1]) >= 0) continue;
                int slot = n;
                while (slot > 0 && _comparer.Compare(r, _results[slot - 1]) < 0) slot--;
                if (n == MaxResults) _results.RemoveAt(n - 1);
                _results.Insert(slot, r);
            }

            Matches = matches;
            int at = selected != null ? _results.IndexOf(selected) : -1;
            Selected = _results.Count == 0 ? -1 : at >= 0 ? at : 0;
            Revision++;
        }

        /// <summary>
        /// Puntuación de una fila; -1 si alguna palabra buscada no abre ninguna de las suyas. Pesa más la palabra entera
        /// que el comienzo, la del rótulo que la de búsqueda y la primera del rótulo; suman las recientes y las disponibles.
        /// </summary>
        private int Score(PaletteRow r)
        {
            int score = 0;
            for (int q = 0; q < _qWords; q++)
            {
                int best = -1;
                int qs = _qStarts[q];
                int ql = _qLengths[q];
                for (int w = 0; w < r.Starts.Length; w++)
                {
                    int wl = r.Lengths[w];
                    if (wl < ql || !Prefix(r.Folded, r.Starts[w], qs, ql)) continue;
                    bool title = w < r.TitleWords;
                    int s = (wl == ql ? 3 : 2) * (title ? 10 : 4) + (w == 0 ? 6 : 0);
                    if (s > best) best = s;
                }

                if (best < 0) return -1;
                score += best;
            }

            if (r.RecentRank >= 0) score += _qWords == 0 ? 100 - r.RecentRank : 8;
            if (r.Available) score += 2;
            return score;
        }

        private bool Prefix(string folded, int start, int qs, int ql)
        {
            for (int k = 0; k < ql; k++)
            {
                if (folded[start + k] != _query[qs + k]) return false;
            }

            return true;
        }

        private sealed class RowComparer : IComparer<PaletteRow>
        {
            public int Compare(PaletteRow a, PaletteRow b)
            {
                if (ReferenceEquals(a, b)) return 0;
                if (a.Score != b.Score) return b.Score.CompareTo(a.Score);
                if (a.Available != b.Available) return a.Available ? -1 : 1;
                if (a.Entry.Order != b.Entry.Order) return a.Entry.Order.CompareTo(b.Entry.Order);
                return string.CompareOrdinal(a.Title, b.Title);
            }
        }

        // ---------------------------------------------------------------- Filas

        private void Bind(GameManager game)
        {
            _game = game;
            _pending = null;
            _pendingRow = null;
            _scannedMinute = long.MinValue;
            _settingsRevision = int.MinValue;
            _console.Clear();
            _all.Clear();
            _results.Clear();
            _recent.Clear();
            Selected = -1;
            _catalog = game.Context.Services.TryGet(out GameCatalog gc) ? gc.Palette : PaletteCatalog.Empty;
            _families = new Dictionary<string, PaletteRow>[_catalog.Count];
            foreach (PaletteDefinition d in _catalog.Console)
            {
                var r = new PaletteRow(d, null) { Title = d.Name, Available = true };
                SettingsModelActions(d, r);
                Index(r);
                _console.Add(r);
            }

            foreach (PaletteDefinition d in _catalog.Orders) _families[d.Index] = new Dictionary<string, PaletteRow>(StringComparer.Ordinal);
            Revision++;
        }

        private static void SettingsModelActions(PaletteDefinition d, PaletteRow r)
        {
            if (ShortcutMap.TryAction(d.ShortcutId, out ShortcutAction action, out CommandTab tab))
            {
                r.Action = action;
                r.Tab = tab;
            }
        }

        private void Keys(CommandSettings settings)
        {
            for (int i = 0; i < _console.Count; i++)
            {
                PaletteRow r = _console[i];
                r.Shortcut = settings.IndexOf(r.Entry.ShortcutId) >= 0 ? SettingKeys.Label(settings.GetText(r.Entry.ShortcutId)) : string.Empty;
            }
        }

        /// <summary>Rehace la lista de filas: consola fija y, por familia, un asunto por fila con su disponibilidad.</summary>
        private void Scan(GameManager game)
        {
            Scans++;
            int gen = ++_generation;
            _all.Clear();
            for (int i = 0; i < _console.Count; i++) _all.Add(_console[i]);
            var services = game.Context.Services;
            services.TryGet(out EconomyState economy);
            foreach (PaletteDefinition d in _catalog.Orders)
            {
                switch (d.Family)
                {
                    case PaletteFamilies.Upgrade:
                        if (services.TryGet(out UpgradeState upgrades) && economy != null) ScanUpgrades(d, gen, upgrades, economy);
                        break;
                    case PaletteFamilies.Manual:
                        if (services.TryGet(out ManualProductionState manual)) ScanManual(d, gen, manual, game);
                        break;
                    case PaletteFamilies.Research:
                        if (services.TryGet(out ResearchState research)) ScanResearch(d, gen, research);
                        break;
                    case PaletteFamilies.Contract:
                        if (services.TryGet(out ContractState contracts)) ScanContracts(d, gen, contracts);
                        break;
                    case PaletteFamilies.Executive:
                        if (services.TryGet(out ExecutiveState executive)) ScanExecutive(d, gen, executive);
                        break;
                }
            }

            int available = 0;
            for (int i = 0; i < _all.Count; i++)
            {
                if (_all[i].Available) available++;
            }

            AvailableCount = available;
            for (int i = _recent.Count - 1; i >= 0; i--)
            {
                PaletteRow r = _recent[i];
                if (r.Kind == PaletteKind.Order && r.Generation != gen)
                {
                    r.RecentRank = -1;
                    r.Recent = false;
                    _recent.RemoveAt(i);
                }
            }

            Rank();
        }

        private PaletteRow Row(PaletteDefinition d, string subject, int gen)
        {
            Dictionary<string, PaletteRow> rows = _families[d.Index];
            if (!rows.TryGetValue(subject, out PaletteRow r))
            {
                r = new PaletteRow(d, subject);
                rows[subject] = r;
            }

            r.Generation = gen;
            _all.Add(r);
            return r;
        }

        private void ScanUpgrades(PaletteDefinition d, int gen, UpgradeState upgrades, EconomyState economy)
        {
            foreach (UpgradeDefinition def in upgrades.Definitions)
            {
                if (!upgrades.IsOffered(def)) continue;
                int level = upgrades.GetLevel(def.Id);
                if (level >= def.MaxLevel) continue;
                PaletteRow r = Row(d, def.Id, gen);
                if (r.Version != level)
                {
                    r.Version = level;
                    Name(r, NoticeTrayModel.Format(d.Title, def.Name, null, (level + 1).ToString(CultureInfo.InvariantCulture)));
                }

                PurchaseCheck check = upgrades.Evaluate(def.Id, economy.Base);
                r.Available = check.CanPurchase;
                r.Reason = r.Available ? string.Empty : UpgradeLabel(check.Status, check.Detail);
            }
        }

        private void ScanManual(PaletteDefinition d, int gen, ManualProductionState manual, GameManager game)
        {
            int limit = ManualProductionState.QueueLimit(game.Context.Modifiers);
            for (int i = 0; i < manual.Stations.Count; i++)
            {
                ManualStation s = manual.Stations[i];
                if (!s.Unlocked) continue;
                PaletteRow r = Row(d, s.Recipe.Id, gen);
                if (r.Version != 0)
                {
                    r.Version = 0;
                    Name(r, NoticeTrayModel.Format(d.Title, s.Recipe.Name, null, d.Amount.ToString(CultureInfo.InvariantCulture)));
                }

                r.Available = s.Pending < limit;
                r.Reason = r.Available ? string.Empty : "COLA COMPLETA " + s.Pending.ToString(CultureInfo.InvariantCulture) + "/" + limit.ToString(CultureInfo.InvariantCulture);
            }
        }

        private void ScanResearch(PaletteDefinition d, int gen, ResearchState research)
        {
            if (!research.Configured) return;
            for (int i = 0; i < research.Files.Count; i++)
            {
                ResearchFile f = research.Files[i];
                if (research.StatusOf(f) != ResearchStatus.Available) continue;
                PaletteRow r = Row(d, f.Id, gen);
                if (r.Version != 0)
                {
                    r.Version = 0;
                    Name(r, NoticeTrayModel.Format(d.Title, f.Definition.Name, f.Code));
                }

                r.Available = research.Openable(f);
                if (r.Available) r.Reason = string.Empty;
                else
                {
                    research.CanOpen(f, out string detail);
                    r.Reason = detail;
                }
            }
        }

        private void ScanContracts(PaletteDefinition d, int gen, ContractState contracts)
        {
            if (!contracts.Configured) return;
            for (int i = 0; i < contracts.Offers.Count; i++)
            {
                ContractOffer o = contracts.Offers[i];
                PaletteRow r = Row(d, o.Id, gen);
                if (r.Version != o.ExpiresAt)
                {
                    r.Version = o.ExpiresAt;
                    Name(r, NoticeTrayModel.Format(d.Title, o.Definition.Name, null, null, ContractState.Number(o.Amount), o.Definition.Label,
                        NoticeTrayModel.When(o.ExpiresAt)));
                }

                r.Available = contracts.CanAccept(o.Id, out string detail) == ContractResult.Ok;
                r.Reason = r.Available ? string.Empty : detail;
            }
        }

        private void ScanExecutive(PaletteDefinition d, int gen, ExecutiveState executive)
        {
            if (!executive.Configured) return;
            for (int i = 0; i < executive.Orders.Count; i++)
            {
                ExecutiveOrder o = executive.Orders[i];
                if (executive.StatusOf(o) == ExecutiveStatus.Locked) continue;
                PaletteRow r = Row(d, o.Id, gen);
                if (r.Version != 0)
                {
                    r.Version = 0;
                    Name(r, NoticeTrayModel.Format(d.Title, o.Name, o.Abbr));
                }

                r.Available = executive.CanIssue(o, out string detail) == ExecutiveResult.Ok;
                r.Reason = r.Available ? string.Empty : detail;
            }
        }

        private static void Name(PaletteRow r, string title)
        {
            r.Title = title;
            Index(r);
        }

        /// <summary>Pliega rótulo, sección y palabras de búsqueda y anota dónde empieza cada palabra.</summary>
        private static void Index(PaletteRow r)
        {
            PaletteDefinition d = r.Entry;
            var words = new List<string>(TextFold.Words(r.Title));
            int titleWords = words.Count;
            words.AddRange(TextFold.Words(d.Section));
            for (int i = 0; i < d.Keywords.Count; i++) words.AddRange(TextFold.Words(d.Keywords[i]));
            if (d.Kind == PaletteKind.Order) words.AddRange(TextFold.Words(d.Name));
            var starts = new int[words.Count];
            var lengths = new int[words.Count];
            var text = new System.Text.StringBuilder();
            for (int i = 0; i < words.Count; i++)
            {
                if (i > 0) text.Append(' ');
                starts[i] = text.Length;
                lengths[i] = words[i].Length;
                text.Append(words[i]);
            }

            r.Folded = text.ToString();
            r.Starts = starts;
            r.Lengths = lengths;
            r.TitleWords = titleWords;
        }

        // ---------------------------------------------------------------- Recientes y parte

        private void Remember(PaletteRow row)
        {
            _recent.Remove(row);
            _recent.Insert(0, row);
            if (_recent.Count > MaxRecent)
            {
                PaletteRow dropped = _recent[_recent.Count - 1];
                dropped.RecentRank = -1;
                dropped.Recent = false;
                _recent.RemoveAt(_recent.Count - 1);
            }

            Rank();
        }

        private void Rank()
        {
            for (int i = 0; i < _recent.Count; i++)
            {
                _recent[i].RecentRank = i;
                _recent[i].Recent = true;
            }
        }

        private void Collect()
        {
            ISimCommand command = _pending;
            PaletteRow row = _pendingRow;
            _pending = null;
            _pendingRow = null;
            bool ok = Outcome(command, out string detail);
            if (ok) Applied++;
            else Denied++;
            string title = row != null ? row.Title : command.Name;
            Report(ok ? "APLICADA: " + title + (detail.Length > 0 ? " · " + detail : string.Empty)
                : "DENEGADA: " + title + (detail.Length > 0 ? " · " + detail : string.Empty), ok);
            _scannedMinute = long.MinValue;
        }

        private void Report(string text, bool ok)
        {
            Feedback = text;
            FeedbackOk = ok;
            Revision++;
        }

        private static string UpgradeLabel(PurchaseStatus status, string detail = null)
        {
            switch (status)
            {
                case PurchaseStatus.Available: return "DISPONIBLE";
                case PurchaseStatus.MaxLevel: return "NIVEL MÁXIMO";
                case PurchaseStatus.InsufficientResources: return "FALTA MATERIAL";
                case PurchaseStatus.RequirementMissing: return string.IsNullOrEmpty(detail) ? "REQUISITO PENDIENTE" : detail;
                case PurchaseStatus.Locked: return "SIN AUTORIZACIÓN";
                default: return "NO DISPONIBLE";
            }
        }

        private static string ManualLabel(OrderStatus status)
        {
            switch (status)
            {
                case OrderStatus.QueueFull: return "COLA COMPLETA";
                case OrderStatus.Locked: return "SIN AUTORIZACIÓN";
                default: return "ORDEN NO VÁLIDA";
            }
        }
    }
}
