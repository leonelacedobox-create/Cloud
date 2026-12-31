using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Text;
using Retaguardia.Core.Timing;
using Retaguardia.Core.Trends;
using Retaguardia.Data.Definitions;
using Retaguardia.Data;
using Retaguardia.Data.Items;
using Retaguardia.Simulation.Trends;

namespace Retaguardia.Presentation
{
    /// <summary>De dónde sale la lista de la izquierda de la ayuda.</summary>
    public enum HelpList
    {
        /// <summary>Las fichas de una sección.</summary>
        Section = 0,

        /// <summary>Resultados de la búsqueda.</summary>
        Search = 1,
    }

    /// <summary>Fila de la lista de fichas.</summary>
    public sealed class HelpRow
    {
        public GlossaryEntry Entry { get; internal set; }
        public string Label { get; internal set; } = string.Empty;
        public string Sub { get; internal set; } = string.Empty;
        public bool Derived { get; internal set; }
        public bool Selected { get; internal set; }

        /// <summary>La ficha aparece en el texto de contexto (parte seleccionado o ayuda bajo el puntero).</summary>
        public bool InContext { get; internal set; }
    }

    /// <summary>Lectura en vivo de la ficha elegida.</summary>
    public sealed class HelpReading
    {
        internal double Shown = double.NaN;
        internal bool Seen;

        public GlossaryReading Definition { get; internal set; }
        public string Label { get; internal set; } = string.Empty;
        public string Value { get; internal set; } = string.Empty;

        /// <summary>El indicador está registrado en la partida.</summary>
        public bool Resolved { get; internal set; }

        internal Func<double> Read;
    }

    /// <summary>
    /// Ayuda y glosario (0.0.75). Al abrirse elige la sección de la pestaña a la vista y reconoce los términos del texto de
    /// contexto: el parte seleccionado en la radio o la ayuda del elemento bajo el puntero. Búsqueda sin mayúsculas ni
    /// acentos con prioridades (la voz exacta, después el principio de una forma, después cualquier forma y por último la
    /// definición), remisiones con historial (ATRÁS), lecturas en vivo de los indicadores de la partida, la última muestra
    /// de la serie de TENDENCIAS que sigue el término y sus menciones en los partes retenidos por la radio. No cursa
    /// órdenes ni cambia la simulación.
    /// </summary>
    public sealed class HelpModel
    {
        public const string Title = "AYUDA Y GLOSARIO";

        public const int MaxResults = 40;

        public const int MaxContext = 8;

        public const int MaxHistory = 16;

        private readonly List<HelpRow> _rows = new List<HelpRow>();
        private readonly List<HelpRow> _rowPool = new List<HelpRow>();
        private readonly List<GlossaryEntry> _context = new List<GlossaryEntry>();
        private readonly List<GlossaryEntry> _links = new List<GlossaryEntry>();
        private readonly List<HelpReading> _readings = new List<HelpReading>();
        private readonly List<GlossaryEntry> _history = new List<GlossaryEntry>();
        private readonly Queue<long> _mentions = new Queue<long>();
        private string[][] _keys = Array.Empty<string[]>();
        private GlossaryCatalog _glossary = GlossaryCatalog.Empty;
        private GaugeRegistry _gauges;
        private TrendState _trends;
        private MilitaryLog _log;
        private long _scanned;
        private long _mentionLast;
        private CampaignTime _mentionTime;
        private string _mentionOrigin = string.Empty;
        private int _trendRevision = -1;
        private bool _contextDirty;
        private int _shownCount = -1;

        public HelpModel()
        {
        }

        /// <summary>El panel está abierto (la vista lo muestra; el anfitrión lo refresca solo entonces).</summary>
        public bool Open { get; private set; }

        public GlossaryCatalog Glossary => _glossary;

        /// <summary>Lector de términos del glosario enlazado (nulo hasta el primer enlace).</summary>
        public GlossaryMatcher Matcher { get; private set; }

        public IReadOnlyList<GlossarySection> Sections => _glossary.Sections;

        /// <summary>Sección a la vista (también la de la pestaña al abrir); -1 sin glosario.</summary>
        public int SectionIndex { get; private set; } = -1;

        public GlossarySection Section => SectionIndex >= 0 && SectionIndex < _glossary.Sections.Count ? _glossary.Sections[SectionIndex] : null;

        /// <summary>Sección de ayuda de la pestaña desde la que se abrió.</summary>
        public int TabSection { get; private set; } = -1;

        public CommandTab Tab { get; private set; }

        public string Query { get; private set; } = string.Empty;

        public HelpList List { get; private set; }

        public IReadOnlyList<HelpRow> Rows => _rows;

        /// <summary>Resultados de la búsqueda antes del tope de filas.</summary>
        public int Results { get; private set; }

        public string ListHeader { get; private set; } = string.Empty;

        public string Header { get; private set; } = string.Empty;

        /// <summary>Términos reconocidos en el texto de contexto, en orden de aparición.</summary>
        public IReadOnlyList<GlossaryEntry> Context => _context;

        public string ContextLabel { get; private set; } = string.Empty;

        public GlossaryEntry Selected { get; private set; }

        public string DetailHeadword { get; private set; } = string.Empty;
        public string DetailTitle { get; private set; } = string.Empty;
        public string DetailKind { get; private set; } = string.Empty;
        public string DetailText { get; private set; } = string.Empty;
        public string DetailForms { get; private set; } = string.Empty;

        /// <summary>Remisiones de la ficha: véase, el término principal de una ficha derivada y las fichas que dependen de ella.</summary>
        public IReadOnlyList<GlossaryEntry> Links => _links;

        public IReadOnlyList<HelpReading> Readings => _readings;

        public bool HasTrend => Selected != null && Selected.Trend != null;

        public string TrendLine { get; private set; } = string.Empty;

        /// <summary>Partes retenidos por la radio que nombran la ficha.</summary>
        public int RadioCount { get; private set; }

        /// <summary>Número del último parte que la nombra (0 si ninguno).</summary>
        public long RadioLast => _mentionLast;

        public string RadioLine { get; private set; } = string.Empty;

        public bool CanBack => _history.Count > 0;

        /// <summary>Sube con cada cambio visible.</summary>
        public int Revision { get; private set; }

        /// <summary>Reconstrucciones de la lista (para el escenario: sin cambios no se rehace nada).</summary>
        public int Rebuilds { get; private set; }

        /// <summary>Clave de pestaña de los atajos (set.key.tab.*) y de las secciones del glosario.</summary>
        public static string TabKey(CommandTab tab)
        {
            switch (tab)
            {
                case CommandTab.Command: return "command";
                case CommandTab.Industry: return "industry";
                case CommandTab.Logistics: return "logistics";
                case CommandTab.Map: return "map";
                case CommandTab.Front: return "front";
                case CommandTab.Personnel: return "personnel";
                case CommandTab.Research: return "research";
                case CommandTab.Doctrine: return "doctrine";
                case CommandTab.Archive: return "archive";
                case CommandTab.Honours: return "honours";
                case CommandTab.Trends: return "trends";
                default: return string.Empty;
            }
        }

        /// <summary>
        /// Enlaza el glosario del catálogo, los indicadores, el registrador y la radio de la partida (comprobaciones de
        /// referencia, sin coste si nada cambió) y, con el panel abierto, refresca lo vivo.
        /// </summary>
        public void Refresh(GameManager game)
        {
            if (game == null) return;
            GlossaryCatalog glossary = game.Context.Services.TryGet(out GameCatalog catalog) && catalog.HasGlossary ? catalog.Glossary : GlossaryCatalog.Empty;
            game.Context.Services.TryGet(out TrendState trends);
            Bind(glossary, game.Context.Gauges, trends, game.Log);
            if (Open) RefreshLive();
        }

        /// <summary>
        /// Tecla con el panel abierto: ESC borra la búsqueda y, sin búsqueda, cierra; RETROCESO vuelve a la ficha anterior.
        /// Devuelve si la tecla era del panel.
        /// </summary>
        public bool OfferKey(string key)
        {
            if (!Open) return false;
            if (key == "Escape")
            {
                if (Query.Length > 0) SetQuery(string.Empty);
                else Hide();
                return true;
            }

            if (key != "Backspace") return false;
            Back();
            return true;
        }

        /// <summary>Enlace directo (pruebas y escenario). Cambiar de glosario rehace el lector y vuelve a la sección de la pestaña.</summary>
        public void Bind(GlossaryCatalog glossary, GaugeRegistry gauges, TrendState trends, MilitaryLog log)
        {
            glossary = glossary ?? GlossaryCatalog.Empty;
            bool changed = !ReferenceEquals(glossary, _glossary) || Matcher == null;
            if (changed)
            {
                _glossary = glossary;
                Matcher = new GlossaryMatcher(glossary);
                BuildKeys();
                _history.Clear();
                Selected = null;
                SectionIndex = TabSection = SectionFor(Tab);
                Query = string.Empty;
            }

            if (!ReferenceEquals(gauges, _gauges) || changed)
            {
                _gauges = gauges;
                foreach (HelpReading r in _readings) Resolve(r);
            }

            _trends = trends;
            if (!ReferenceEquals(log, _log))
            {
                _log = log;
                ResetMentions();
            }

            if (changed || _contextDirty) Rebuild();
        }

        public void Show() => SetOpen(true);

        public void Hide() => SetOpen(false);

        public void Toggle() => SetOpen(!Open);

        private void SetOpen(bool open)
        {
            if (Open == open) return;
            Open = open;
            Revision++;
        }

        /// <summary>
        /// Abre la ayuda sobre una pestaña y un texto de contexto: la sección de la pestaña, la búsqueda en blanco, el historial
        /// vacío y, si el texto nombra términos, el primero elegido.
        /// </summary>
        public void OpenFor(CommandTab tab, string context, string contextLabel)
        {
            Tab = tab;
            Open = true;
            Query = string.Empty;
            _history.Clear();
            TabSection = SectionFor(tab);
            SectionIndex = TabSection;
            ApplyContext(context, contextLabel);
            Selected = _context.Count > 0 ? _context[0] : null;
            if (Selected != null) SectionIndex = Selected.Section.Index;
            Rebuild();
        }

        /// <summary>Cambia el texto de contexto sin mover la ficha elegida (la radio selecciona otro parte).</summary>
        public void SetContext(string context, string contextLabel)
        {
            ApplyContext(context, contextLabel);
            if (Matcher != null) Rebuild();
        }

        private void ApplyContext(string context, string contextLabel)
        {
            _context.Clear();
            if (Matcher != null && !string.IsNullOrEmpty(context)) Matcher.Terms(context, _context, MaxContext);
            ContextLabel = _context.Count > 0 ? contextLabel ?? string.Empty : string.Empty;
            _contextDirty = Matcher == null;
        }

        /// <summary>Términos distintos de un texto (para las fichas de la consola de radio).</summary>
        public int TermsIn(string text, List<GlossaryEntry> into, int max = MaxContext) => Matcher != null ? Matcher.Terms(text, into, max) : 0;

        public void SetQuery(string query)
        {
            query = (query ?? string.Empty).Trim();
            if (query == Query) return;
            Query = query;
            Rebuild();
        }

        public void SelectSection(int index)
        {
            if (index < 0 || index >= _glossary.Sections.Count) return;
            SectionIndex = index;
            Query = string.Empty;
            Rebuild();
        }

        /// <summary>Elige una ficha desde la lista (sin historial).</summary>
        public void Select(GlossaryEntry entry)
        {
            if (entry == null || entry == Selected) return;
            Selected = entry;
            if (Query.Length == 0) SectionIndex = entry.Section.Index;
            Rebuild();
        }

        public bool Select(string id)
        {
            GlossaryEntry e = _glossary.Get(id);
            if (e == null) return false;
            Select(e);
            return true;
        }

        /// <summary>Sigue una remisión: la ficha actual pasa al historial.</summary>
        /// <summary>Remisiones seguidas desde que se creó el modelo (la instrucción inicial las observa).</summary>
        public int Follows { get; private set; }

        public void Follow(GlossaryEntry entry)
        {
            if (entry == null || entry == Selected) return;
            Follows++;
            if (Selected != null)
            {
                _history.Add(Selected);
                if (_history.Count > MaxHistory) _history.RemoveAt(0);
            }

            Selected = entry;
            Query = string.Empty;
            SectionIndex = entry.Section.Index;
            Rebuild();
        }

        public bool Back()
        {
            if (_history.Count == 0) return false;
            GlossaryEntry e = _history[_history.Count - 1];
            _history.RemoveAt(_history.Count - 1);
            Selected = e;
            Query = string.Empty;
            SectionIndex = e.Section.Index;
            Rebuild();
            return true;
        }

        /// <summary>Lecturas en vivo, última muestra de la serie y menciones en la radio. Sin cambios no asigna memoria.</summary>
        public void RefreshLive()
        {
            bool changed = false;
            for (int i = 0; i < _readings.Count; i++) changed |= UpdateReading(_readings[i]);
            changed |= UpdateTrend(false);
            changed |= UpdateMentions();
            if (changed) Revision++;
        }

        private int SectionFor(CommandTab tab)
        {
            GlossarySection s = _glossary.SectionForTab(TabKey(tab));
            return s != null ? s.Index : _glossary.Sections.Count > 0 ? 0 : -1;
        }

        private void BuildKeys()
        {
            IReadOnlyList<GlossaryEntry> entries = _glossary.Entries;
            _keys = new string[entries.Count][];
            for (int i = 0; i < entries.Count; i++)
            {
                GlossaryEntry e = entries[i];
                var keys = new List<string> { TextFold.Key(e.Headword) };
                if (e.Title.Length > 0) keys.Add(TextFold.Key(e.Title));
                foreach (string[] w in e.FormWords)
                {
                    string k = string.Join(" ", w);
                    if (!keys.Contains(k)) keys.Add(k);
                }

                _keys[i] = keys.ToArray();
            }
        }

        /// <summary>Prioridad de una ficha para la búsqueda (0 la mejor); -1 si no responde.</summary>
        public int Score(GlossaryEntry e, string queryKey, string[] queryWords)
        {
            if (e == null || queryKey.Length == 0) return -1;
            string[] keys = _keys[e.Index];
            for (int i = 0; i < keys.Length; i++)
                if (keys[i] == queryKey) return 0;
            for (int i = 0; i < keys.Length; i++)
                if (keys[i].StartsWith(queryKey, StringComparison.Ordinal)) return 1;
            for (int i = 0; i < keys.Length; i++)
                if (keys[i].IndexOf(queryKey, StringComparison.Ordinal) >= 0) return 2;
            for (int i = 0; i < queryWords.Length; i++)
                if (e.SearchText.IndexOf(queryWords[i], StringComparison.Ordinal) < 0) return -1;
            return 3;
        }

        private void Rebuild()
        {
            Rebuilds++;
            Revision++;
            _contextDirty = false;
            ReleaseRows();
            string queryKey = TextFold.Key(Query);
            if (queryKey.Length > 0)
            {
                List = HelpList.Search;
                string[] words = queryKey.Split(' ');
                var scored = new List<KeyValuePair<int, GlossaryEntry>>();
                foreach (GlossaryEntry e in _glossary.Entries)
                {
                    int s = Score(e, queryKey, words);
                    if (s >= 0) scored.Add(new KeyValuePair<int, GlossaryEntry>(s, e));
                }

                // Por prioridad; a igualdad, los términos redactados antes que las fichas derivadas y después el orden de lectura.
                scored.Sort((a, b) => a.Key != b.Key ? a.Key.CompareTo(b.Key)
                    : a.Value.Derived != b.Value.Derived ? a.Value.Derived.CompareTo(b.Value.Derived)
                    : a.Value.Index.CompareTo(b.Value.Index));
                Results = scored.Count;
                for (int i = 0; i < scored.Count && i < MaxResults; i++) AddRow(scored[i].Value);
                ListHeader = scored.Count == 0
                    ? "BÚSQUEDA «" + Query + "»: SIN RESULTADOS"
                    : "BÚSQUEDA «" + Query + "»: " + Count(scored.Count, "RESULTADO", "RESULTADOS")
                      + (scored.Count > MaxResults ? " · SE MUESTRAN " + MaxResults : string.Empty);
            }
            else
            {
                List = HelpList.Section;
                Results = 0;
                GlossarySection section = Section;
                if (section != null)
                {
                    foreach (GlossaryEntry e in section.Entries) AddRow(e);
                    ListHeader = section.Name + " · " + Count(section.Terms, "TÉRMINO", "TÉRMINOS")
                                 + (section.Cards > 0 ? " · " + Count(section.Cards, "FICHA DEL CATÁLOGO", "FICHAS DEL CATÁLOGO") : string.Empty);
                }
                else
                {
                    ListHeader = "GLOSARIO NO DISPONIBLE EN ESTE CATÁLOGO";
                }
            }

            GlossarySection tabSection = TabSection >= 0 && TabSection < _glossary.Sections.Count ? _glossary.Sections[TabSection] : null;
            Header = _glossary.IsEmpty
                ? "SIN GLOSARIO"
                : "AYUDA DE LA PESTAÑA " + TabLabel(Tab) + ": " + (tabSection != null ? tabSection.Name : "SIN SECCIÓN")
                  + " · " + _glossary.Terms + " TÉRMINOS Y " + _glossary.Cards + " FICHAS EN " + _glossary.Sections.Count + " SECCIONES";
            BuildDetail();
        }

        private static readonly TabsModel LabelSource = new TabsModel();

        /// <summary>Pestañas de reglamento (rótulos y atajos), sin autorizaciones.</summary>
        internal static TabsModel TabSource => LabelSource;

        public static string TabLabel(CommandTab tab)
        {
            IReadOnlyList<TabInfo> tabs = LabelSource.Tabs;
            for (int i = 0; i < tabs.Count; i++)
                if (tabs[i].Tab == tab) return tabs[i].Label;
            return tab.ToString().ToUpperInvariant();
        }

        private void AddRow(GlossaryEntry e)
        {
            HelpRow row;
            if (_rowPool.Count > 0)
            {
                row = _rowPool[_rowPool.Count - 1];
                _rowPool.RemoveAt(_rowPool.Count - 1);
            }
            else
            {
                row = new HelpRow();
            }

            row.Entry = e;
            row.Label = e.Headword;
            row.Sub = e.Title.Length > 0 ? e.Title : string.Empty;
            row.Derived = e.Derived;
            row.Selected = e == Selected;
            row.InContext = _context.Contains(e);
            _rows.Add(row);
        }

        private void ReleaseRows()
        {
            _rowPool.AddRange(_rows);
            _rows.Clear();
        }

        private void BuildDetail()
        {
            _links.Clear();
            _readings.Clear();
            GlossaryEntry e = Selected;
            if (e == null)
            {
                GlossarySection s = Section;
                DetailHeadword = s != null ? s.Name : string.Empty;
                DetailTitle = string.Empty;
                DetailKind = s != null ? "SECCIÓN DEL GLOSARIO" : string.Empty;
                DetailText = s != null ? s.Description : string.Empty;
                DetailForms = string.Empty;
                TrendLine = string.Empty;
                ResetMentions();
                return;
            }

            DetailHeadword = e.Headword;
            DetailTitle = e.Title;
            DetailKind = e.Section.Name + " · " + (e.Derived ? "FICHA DEL CATÁLOGO" : "TÉRMINO");
            DetailText = e.Text;
            DetailForms = e.Forms.Count > 0 ? "SE RECONOCE EN LOS PARTES COMO " + string.Join(" · ", e.Forms) : "SIN FORMA PROPIA EN LOS PARTES";
            if (e.Parent != null) _links.Add(e.Parent);
            foreach (GlossaryEntry s in e.SeeAlso)
                if (!_links.Contains(s)) _links.Add(s);
            foreach (GlossaryEntry c in e.Children)
                if (!_links.Contains(c)) _links.Add(c);
            foreach (GlossaryReading d in e.Readings)
            {
                var r = new HelpReading { Definition = d, Label = d.Label };
                Resolve(r);
                UpdateReading(r);
                _readings.Add(r);
            }

            UpdateTrend(true);
            ResetMentions();
            UpdateMentions();
        }

        private void Resolve(HelpReading r)
        {
            r.Read = null;
            r.Resolved = _gauges != null && _gauges.TryResolve(r.Definition.Gauge, out r.Read);
            r.Seen = false;
        }

        private bool UpdateReading(HelpReading r)
        {
            double v = r.Read != null ? r.Read() : double.NaN;
            if (r.Seen && (v == r.Shown || (double.IsNaN(v) && double.IsNaN(r.Shown)))) return false;
            r.Seen = true;
            r.Shown = v;
            r.Value = !r.Resolved ? "SIN ENLACE" : FormatReading(r.Definition, v);
            return true;
        }

        /// <summary>Valor de una lectura con su unidad ("89 %", "34 H", "1.2 K KG"). S/D sin dato.</summary>
        public static string FormatReading(GlossaryReading d, double v)
        {
            if (double.IsNaN(v)) return TrendFormat.NoData;
            if (double.IsInfinity(v)) return d.Unit == "H" ? "SIN CONSUMO" : TrendFormat.NoData;
            double x = v * d.Scale;
            string num;
            if (d.Decimals >= 0)
            {
                num = x.ToString("F" + d.Decimals, CultureInfo.InvariantCulture);
            }
            else
            {
                double a = Math.Abs(x);
                num = a >= 1e6 ? (x / 1e6).ToString("0.00", CultureInfo.InvariantCulture) + " M"
                    : a >= 1e4 ? (x / 1e3).ToString("0.0", CultureInfo.InvariantCulture) + " K"
                    : a >= 100 ? x.ToString("0", CultureInfo.InvariantCulture)
                    : a >= 10 ? x.ToString("0.0", CultureInfo.InvariantCulture)
                    : x.ToString("0.00", CultureInfo.InvariantCulture);
            }

            return d.Unit.Length > 0 ? num + " " + d.Unit : num;
        }

        private bool UpdateTrend(bool force)
        {
            TrendDefinition series = Selected != null ? Selected.Trend : null;
            if (series == null)
            {
                bool had = TrendLine.Length > 0;
                TrendLine = string.Empty;
                _trendRevision = -1;
                return had;
            }

            int revision = _trends != null ? _trends.Revision : -2;
            if (!force && revision == _trendRevision) return false;
            _trendRevision = revision;
            string head = "SERIE " + series.Abbreviation + " · " + series.Name;
            int index = _trends != null ? _trends.IndexOf(series.Id) : -1;
            TrendTrack track = _trends != null && _trends.Tracks.Count > 0 ? _trends.Tracks[0] : null;
            if (index < 0 || track == null || track.Count == 0)
            {
                TrendLine = head + " · SIN MUESTRAS";
                return true;
            }

            float v = track.Latest(index);
            TrendLine = head + " · ÚLTIMA MUESTRA " + TrendFormat.Value(series, v, true) + " (" + new CampaignTime(track.LastMinute * 60) + ")";
            return true;
        }

        private void ResetMentions()
        {
            _mentions.Clear();
            _scanned = 0;
            _mentionLast = 0;
            _mentionOrigin = string.Empty;
            RadioCount = 0;
            RadioLine = string.Empty;
        }

        /// <summary>
        /// Menciones en los partes retenidos: solo se leen los partes nuevos desde la última vez; los que salen del registro
        /// se descuentan por su número.
        /// </summary>
        private bool UpdateMentions()
        {
            GlossaryEntry e = Selected;
            if (e == null || _log == null || Matcher == null) return false;
            int count = _log.Count;
            long oldest = count > 0 ? _log[0].Sequence : long.MaxValue;
            bool changed = false;
            while (_mentions.Count > 0 && _mentions.Peek() < oldest)
            {
                _mentions.Dequeue();
                changed = true;
            }

            // Solo la cola nueva: hacia atrás hasta el último parte ya leído.
            int first = count;
            while (first > 0 && _log[first - 1].Sequence > _scanned) first--;
            for (int i = first; i < count; i++)
            {
                LogEntry entry = _log[i];
                _scanned = entry.Sequence;
                if (!Matcher.Mentions(entry.Message, e)) continue;
                _mentions.Enqueue(entry.Sequence);
                _mentionLast = entry.Sequence;
                _mentionTime = entry.Time;
                _mentionOrigin = entry.Origin;
                changed = true;
            }

            if (!changed && RadioLine.Length > 0 && count == _shownCount) return false;
            RadioCount = _mentions.Count;
            RadioLine = RadioCount == 0
                ? "SIN MENCIONES EN LOS " + count + " PARTES RETENIDOS POR LA RADIO"
                : "NOMBRADO EN " + RadioCount + " DE " + count + " PARTES RETENIDOS · ÚLTIMO #" + _mentionLast + " " + _mentionTime + " " + _mentionOrigin;
            _shownCount = count;
            return true;
        }

        private static string Count(int n, string one, string many) => n.ToString(CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many);
    }
}
