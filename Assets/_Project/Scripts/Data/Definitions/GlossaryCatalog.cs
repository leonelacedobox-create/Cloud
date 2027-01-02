using System;
using System.Collections.Generic;
using Retaguardia.Core.Text;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Definitions
{
    /// <summary>
    /// Glosario resuelto (0.0.75): secciones, términos redactados de glossary.json y fichas derivadas de las tablas del
    /// catálogo que citan sus fuentes. Se construye una vez al cargar el catálogo y no cambia durante la partida.
    /// Las formas que reconoce el lector de textos son únicas: entre términos redactados lo exige el validador; con las
    /// fichas derivadas, la primera que la reclama se la queda (los términos antes que las fuentes, las fuentes por orden)
    /// y la cesión queda anotada.
    /// </summary>
    public sealed class GlossaryCatalog
    {
        public const string DerivedPrefix = "glo.";

        private readonly Dictionary<string, GlossaryEntry> _byId = new Dictionary<string, GlossaryEntry>(StringComparer.Ordinal);
        private readonly Dictionary<string, GlossarySection> _byTab = new Dictionary<string, GlossarySection>(StringComparer.Ordinal);
        private readonly Dictionary<string, GlossaryEntry> _bySource = new Dictionary<string, GlossaryEntry>(StringComparer.Ordinal);
        private readonly List<GlossarySection> _sections = new List<GlossarySection>();
        private readonly List<GlossaryEntry> _entries = new List<GlossaryEntry>();
        private readonly List<string> _ceded = new List<string>();

        public static readonly GlossaryCatalog Empty = new GlossaryCatalog();

        private GlossaryCatalog()
        {
        }

        public IReadOnlyList<GlossarySection> Sections => _sections;

        /// <summary>Todas las fichas en el orden de lectura: por sección, primero los términos y después las fichas derivadas.</summary>
        public IReadOnlyList<GlossaryEntry> Entries => _entries;

        /// <summary>Formas repetidas que se quedó otra ficha ("FORMA 'PN' DE glo.nodes.nd.pn CEDIDA A glo.sectors.sec.pn").</summary>
        public IReadOnlyList<string> Ceded => _ceded;

        public int Terms { get; private set; }

        public int Cards { get; private set; }

        public int Forms { get; private set; }

        public bool IsEmpty => _entries.Count == 0;

        public GlossaryEntry Get(string id) => id != null && _byId.TryGetValue(id, out GlossaryEntry e) ? e : null;

        /// <summary>Sección de ayuda de una pestaña por la clave de su atajo ("front" para set.key.tab.front).</summary>
        public GlossarySection SectionForTab(string tab) => tab != null && _byTab.TryGetValue(tab, out GlossarySection s) ? s : null;

        /// <summary>Ficha derivada de una definición del catálogo (por tabla e identificador).</summary>
        public GlossaryEntry CardOf(GlossaryTable table, string sourceId) =>
            sourceId != null && _bySource.TryGetValue(SourceKey(table, sourceId), out GlossaryEntry e) ? e : null;

        public static string CardId(GlossaryTable table, string sourceId) => DerivedPrefix + TableKey(table) + "." + sourceId;

        public static string TableKey(GlossaryTable table)
        {
            switch (table)
            {
                case GlossaryTable.RouteNodes: return "nodes";
                case GlossaryTable.SectorStatus: return "status";
                case GlossaryTable.ThreatBands: return "bands";
                case GlossaryTable.ThreatStages: return "stages";
                case GlossaryTable.HoldGrades: return "hold";
                default: return table.ToString().ToLowerInvariant();
            }
        }

        private static string SourceKey(GlossaryTable table, string id) => ((int)table).ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + id;

        /// <summary>Construye el glosario. Sin definiciones, el glosario vacío.</summary>
        public static GlossaryCatalog Build(GameCatalog catalog, IReadOnlyList<GlossaryDefinition> definitions)
        {
            if (definitions == null || definitions.Count == 0) return Empty;
            var g = new GlossaryCatalog();
            var sectionById = new Dictionary<string, GlossarySection>(StringComparer.Ordinal);
            var sectionDefs = new List<GlossaryDefinition>();
            var terms = new List<GlossaryDefinition>();
            var sources = new List<GlossaryDefinition>();
            for (int i = 0; i < definitions.Count; i++)
            {
                GlossaryDefinition d = definitions[i];
                if (d.Kind == GlossaryKind.Section) sectionDefs.Add(d);
                else if (d.Kind == GlossaryKind.Term) terms.Add(d);
                else sources.Add(d);
            }

            sectionDefs.Sort(ByOrder);
            foreach (GlossaryDefinition d in sectionDefs)
            {
                var s = new GlossarySection { Index = g._sections.Count, Id = d.Id, Name = d.Name, Description = d.Description, Tabs = d.Tabs };
                g._sections.Add(s);
                sectionById[d.Id] = s;
                foreach (string tab in d.Tabs)
                    if (!g._byTab.ContainsKey(tab)) g._byTab[tab] = s;
            }

            // Términos por sección y orden; fuentes por orden (su orden decide quién se queda una forma repetida).
            terms.Sort((a, b) =>
            {
                int sa = sectionById.TryGetValue(a.Section, out GlossarySection x) ? x.Index : int.MaxValue;
                int sb = sectionById.TryGetValue(b.Section, out GlossarySection y) ? y.Index : int.MaxValue;
                return sa != sb ? sa.CompareTo(sb) : ByOrder(a, b);
            });
            sources.Sort(ByOrder);

            var claimed = new Dictionary<string, GlossaryEntry>(StringComparer.Ordinal);
            var termEntries = new List<KeyValuePair<GlossaryDefinition, GlossaryEntry>>();
            foreach (GlossaryDefinition d in terms)
            {
                if (!sectionById.TryGetValue(d.Section, out GlossarySection section)) continue;
                var e = new GlossaryEntry
                {
                    Id = d.Id,
                    Section = section,
                    Headword = d.Name,
                    Title = d.Title,
                    Text = d.Description,
                };
                g.Claim(claimed, e, d.Name);
                g.Claim(claimed, e, d.Title);
                foreach (string a in d.Aliases) g.Claim(claimed, e, a);
                if (d.Gauge.Length > 0)
                {
                    e.Readings = new[]
                    {
                        new GlossaryReading
                        {
                            Label = d.Reading.Length > 0 ? d.Reading : "LECTURA",
                            Gauge = d.Gauge,
                            Unit = d.Unit,
                            Decimals = d.Decimals,
                            Scale = d.Scale,
                        },
                    };
                }

                if (d.Trend.Length > 0 && catalog != null) e.Trend = catalog.Trends.SeriesOf(d.Trend);
                section.EntryList.Add(e);
                section.Terms++;
                g._byId[e.Id] = e;
                termEntries.Add(new KeyValuePair<GlossaryDefinition, GlossaryEntry>(d, e));
            }

            foreach (KeyValuePair<GlossaryDefinition, GlossaryEntry> p in termEntries)
            {
                var see = new List<GlossaryEntry>();
                foreach (string id in p.Key.SeeAlso)
                {
                    GlossaryEntry other = g.Get(id);
                    if (other != null && other != p.Value && !see.Contains(other)) see.Add(other);
                }

                p.Value.SeeAlso = see;
            }

            g.Terms = termEntries.Count;
            if (catalog != null)
            {
                foreach (GlossaryDefinition src in sources)
                {
                    if (!sectionById.TryGetValue(src.Section, out GlossarySection section)) continue;
                    GlossaryEntry parent = src.Parent.Length > 0 ? g.Get(src.Parent) : null;
                    bool codesOnly = src.Table == GlossaryTable.Abbreviations;
                    foreach (Card c in CardsOf(catalog, src.Table))
                    {
                        string id = CardId(src.Table, c.SourceId);
                        if (g._byId.ContainsKey(id)) continue;

                        // El cuadro de abreviaturas solo explica lo que nadie explica ya: un código con término o ficha propia
                        // (TRC, los indicativos de sector) se queda en su entrada, y el significado no se reclama como forma
                        // (HORAS, KILÓMETROS son palabras de la prosa, no voces del glosario).
                        if (codesOnly && claimed.ContainsKey(FormKey(c.Abbreviation))) continue;
                        bool qualified = src.Qualifier.Length > 0;
                        var e = new GlossaryEntry
                        {
                            Id = id,
                            Section = section,
                            Headword = c.Abbreviation.Length > 0 ? c.Abbreviation : qualified ? src.Qualifier + " " + c.Name : c.Name,
                            Title = c.Abbreviation.Length > 0 ? c.Name : string.Empty,
                            Text = Join(c.Text, src.Description),
                            Derived = true,
                            Table = src.Table,
                            SourceId = c.SourceId,
                            Parent = parent,
                            Readings = c.Readings,
                        };
                        g.Claim(claimed, e, c.Abbreviation);
                        if (codesOnly)
                        {
                            if (parent != null)
                            {
                                e.SeeAlso = new[] { parent };
                                parent.ChildList.Add(e);
                            }

                            section.EntryList.Add(e);
                            section.Cards++;
                            g._byId[id] = e;
                            g._bySource[SourceKey(src.Table, c.SourceId)] = e;
                            g.Cards++;
                            continue;
                        }

                        if (qualified) g.Claim(claimed, e, src.Qualifier + " " + c.Name);
                        if (!qualified || src.Bare) g.Claim(claimed, e, c.Name);
                        foreach (string extra in c.Extra)
                        {
                            if (qualified) g.Claim(claimed, e, src.Qualifier + " " + extra);
                            if (!qualified || src.Bare) g.Claim(claimed, e, extra);
                        }

                        if (parent != null)
                        {
                            e.SeeAlso = new[] { parent };
                            parent.ChildList.Add(e);
                        }

                        section.EntryList.Add(e);
                        section.Cards++;
                        g._byId[id] = e;
                        g._bySource[SourceKey(src.Table, c.SourceId)] = e;
                        g.Cards++;
                    }
                }
            }

            foreach (GlossarySection s in g._sections)
            {
                foreach (GlossaryEntry e in s.EntryList)
                {
                    e.Index = g._entries.Count;
                    var key = new System.Text.StringBuilder();
                    key.Append(TextFold.FoldText(e.Headword));
                    if (e.Title.Length > 0) key.Append('|').Append(TextFold.FoldText(e.Title));
                    foreach (string f in e.FormList) key.Append('|').Append(TextFold.FoldText(f));
                    e.SearchKey = key.ToString();
                    e.SearchText = TextFold.FoldText(e.Text);
                    g.Forms += e.FormList.Count;
                    g._entries.Add(e);
                }
            }

            return g;
        }

        private static int ByOrder(GlossaryDefinition a, GlossaryDefinition b) =>
            a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id);

        private static string Join(string a, string b)
        {
            if (string.IsNullOrEmpty(b)) return a ?? string.Empty;
            if (string.IsNullOrEmpty(a)) return b;
            return a + " " + b;
        }

        /// <summary>Clave plegada de una forma; vacía si no vale como forma (menos de dos caracteres o sin letras).</summary>
        /// <summary>Unidad de la existencia de un artículo: KG o L si los tiene; las piezas, por su abreviatura ("109 RAC").</summary>
        public static string StockUnit(ItemDefinition d)
        {
            string unit = d.Unit ?? string.Empty;
            if (unit.Length > 0 && unit != "u") return unit.ToUpperInvariant();
            return d.Abbreviation ?? string.Empty;
        }

                public static string FormKey(string form)
        {
            string key = TextFold.Key(form);
            if (key.Length < 2) return string.Empty;
            for (int i = 0; i < key.Length; i++)
                if (char.IsLetter(key[i])) return key;
            return string.Empty;
        }

        private void Claim(Dictionary<string, GlossaryEntry> claimed, GlossaryEntry e, string form)
        {
            if (string.IsNullOrEmpty(form)) return;
            string key = FormKey(form);
            if (key.Length == 0) return;
            if (claimed.TryGetValue(key, out GlossaryEntry owner))
            {
                if (owner != e) _ceded.Add("FORMA '" + form + "' DE " + e.Id + " CEDIDA A " + owner.Id);
                return;
            }

            claimed[key] = e;
            e.FormList.Add(form);
            e.WordList.Add(key.Split(' '));
        }

        /// <summary>Ficha en bruto de una definición del catálogo.</summary>
        private sealed class Card
        {
            public string SourceId = string.Empty;
            public string Abbreviation = string.Empty;
            public string Name = string.Empty;
            public string Text = string.Empty;
            public string[] Extra = Array.Empty<string>();
            public GlossaryReading[] Readings = Array.Empty<GlossaryReading>();
        }

        private static Card C(string id, string abbr, string name, string text, params string[] extra) => new Card
        {
            SourceId = id ?? string.Empty,
            Abbreviation = (abbr ?? string.Empty).Trim(),
            Name = (name ?? string.Empty).Trim(),
            Text = (text ?? string.Empty).Trim(),
            Extra = extra ?? Array.Empty<string>(),
        };

        private static IEnumerable<Card> CardsOf(GameCatalog c, GlossaryTable table)
        {
            switch (table)
            {
                case GlossaryTable.Sectors:
                    foreach (SectorDefinition d in c.Sectors)
                    {
                        Card card = C(d.Id, d.Callsign, d.Name, d.Description);
                        card.Readings = new[]
                        {
                            new GlossaryReading { Label = "INTEGRIDAD", Gauge = GaugeKeys.Integrity + d.Id, Unit = "%", Decimals = 0, Scale = 100 },
                            new GlossaryReading { Label = "TIEMPO RESTANTE DE COMBATE", Gauge = GaugeKeys.Endurance + d.Id, Unit = "H", Decimals = 0, Scale = 1 },
                        };
                        yield return card;
                    }

                    break;
                case GlossaryTable.RouteNodes:
                    foreach (RouteNodeDefinition d in c.RouteNodes) yield return C(d.Id, d.Callsign, d.Name, d.Description);
                    break;
                case GlossaryTable.Lines:
                    foreach (LineDefinition d in c.Lines) yield return C(d.Id, d.Abbreviation, d.Name, d.Description);
                    break;
                case GlossaryTable.Generators:
                    foreach (GeneratorDefinition d in c.Generators) yield return C(d.Id, d.Abbreviation, d.Name, d.Description);
                    break;
                case GlossaryTable.Facilities:
                    foreach (FacilityDefinition d in c.Facilities) yield return C(d.Id, d.Abbreviation, d.Name, d.Description);
                    break;
                case GlossaryTable.Items:
                    for (int i = 0; i < c.Items.Count; i++)
                    {
                        ItemDefinition d = c.Items[i];
                        Card card = C(d.Id, d.Abbreviation, d.Name, d.Description);
                        card.Readings = new[]
                        {
                            new GlossaryReading { Label = "EXISTENCIAS EN BASE CENTRAL", Gauge = GaugeKeys.Stock + d.Id, Unit = StockUnit(d), Decimals = -1, Scale = 1 },
                        };
                        yield return card;
                    }

                    break;
                case GlossaryTable.Vehicles:
                    foreach (VehicleDefinition d in c.Vehicles) yield return C(d.Id, d.Code, d.Name, d.Description);
                    break;
                case GlossaryTable.Squads:
                    foreach (SquadDefinition d in c.Squads) yield return C(d.Id, d.Short, d.Name, d.Description);
                    break;
                case GlossaryTable.Ranks:
                    foreach (RankDefinition d in c.Ranks)
                    {
                        string text = d.Command
                            ? "Empleo con mando: encabeza una escuadra o una pieza y, sin su jefe, asume el mando accidental."
                            : "Empleo de tropa, sin mando de escuadra.";
                        yield return C(d.Id, d.Short, d.Name, text);
                    }

                    break;
                case GlossaryTable.Trades:
                    foreach (TradeDefinition d in c.Trades) yield return C(d.Id, d.Abbr, d.Name, d.Description, d.Singular);
                    break;
                case GlossaryTable.Infected:
                    foreach (InfectedDefinition d in c.Infected) yield return C(d.Id, string.Empty, d.Name, d.Description, d.Noun);
                    break;
                case GlossaryTable.Recon:
                    foreach (ReconDefinition d in c.Recon) yield return C(d.Id, d.Abbr, d.Name, d.Description);
                    break;
                case GlossaryTable.SectorStatus:
                    foreach (SectorStatusDefinition d in c.SectorStatuses) yield return C(d.Id, string.Empty, d.Name, d.Description);
                    break;
                case GlossaryTable.Endurance:
                    foreach (EnduranceLevelDefinition d in c.EnduranceLevels) yield return C(d.Id, string.Empty, d.Name, d.Description);
                    break;
                case GlossaryTable.Fatigue:
                    foreach (FatigueLevelDefinition d in c.FatigueLevels) yield return C(d.Id, string.Empty, d.Name, d.Description);
                    break;
                case GlossaryTable.Morale:
                    foreach (MoraleDefinition d in c.Morale)
                        if (d.Kind == MoraleKind.Level) yield return C(d.Id, string.Empty, d.Name, d.Description);
                    break;
                case GlossaryTable.Experience:
                    foreach (ExperienceDefinition d in c.Experience)
                        if (d.Kind == ExperienceKind.Grade) yield return C(d.Id, string.Empty, d.Name, d.Description, d.Plural);
                    break;
                case GlossaryTable.ThreatBands:
                    foreach (ThreatBandDefinition d in c.ThreatBands) yield return C(d.Id, string.Empty, d.Name, d.Description);
                    break;
                case GlossaryTable.ThreatStages:
                    foreach (ThreatStageDefinition d in c.ThreatStages) yield return C(d.Id, string.Empty, d.Name, d.Description);
                    break;
                case GlossaryTable.Exploitation:
                    foreach (ExploitationDefinition d in c.Exploitations) yield return C(d.Id, string.Empty, d.Name, d.Description);
                    break;
                case GlossaryTable.HoldGrades:
                    foreach (HoldGradeDefinition d in c.HoldGrades) yield return C(d.Id, string.Empty, d.Name, d.Description);
                    break;
                case GlossaryTable.Abbreviations:
                    foreach (Card card in AbbreviationCards(c)) yield return card;
                    break;
            }
        }

        /// <summary>
        /// Fichas del cuadro de abreviaturas (0.0.94), en orden alfabético de la abreviatura: cada entrada del cuadro de
        /// style.json y cada código o truncamiento de las familias marcadas para la ayuda que no respalda el cuadro, con su
        /// significado (el nombre de la entrada del catálogo) y la descripción de su familia.
        /// </summary>
        private static List<Card> AbbreviationCards(GameCatalog c)
        {
            var cards = new List<Card>();
            if (!c.HasStyle) return cards;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (StyleDefinition d in c.Style.Legend)
            {
                if (!seen.Add(AbbreviationRules.Normal(d.Abbr))) continue;
                cards.Add(C(d.Id, d.Abbr, d.Name, d.Description));
            }

            foreach (StyleAbbreviation a in c.Style.Abbreviations)
            {
                if (a.Family == null || !a.Family.Glossary || a.Legend != null) continue;

                // De las familias de abreviaturas solo entran los truncamientos (INTEG., M.RET.): CAJAS o BAJAS son palabras.
                if (a.Family.Class == AbbreviationClass.Abbreviation && a.Abbr.IndexOf('.') < 0) continue;
                if (!seen.Add(AbbreviationRules.Normal(a.Abbr))) continue;
                cards.Add(C(a.Source + "." + a.EntryId, a.Abbr, a.Meaning, a.Kind));
            }

            cards.Sort((x, y) => string.CompareOrdinal(TextFold.Key(x.Abbreviation), TextFold.Key(y.Abbreviation)));
            return cards;
        }
    }
}
