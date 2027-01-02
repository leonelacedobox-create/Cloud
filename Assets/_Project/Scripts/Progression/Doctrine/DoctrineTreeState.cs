using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Unlocks;

namespace Retaguardia.Progression.Doctrine
{
    /// <summary>Situación de una norma del árbol para el mando.</summary>
    public enum DoctrineTreeStatus
    {
        /// <summary>Faltan normas previas de su rama con el rango exigido.</summary>
        Locked = 0,
        /// <summary>Requisitos cumplidos, pero el archivo no cubre el siguiente rango.</summary>
        Short = 1,
        /// <summary>Se puede adoptar el siguiente rango.</summary>
        Available = 2,
        /// <summary>Todos sus rangos adoptados.</summary>
        Maxed = 3,
    }

    /// <summary>Resultado de una orden a la Junta de Doctrina.</summary>
    public enum DoctrineTreeResult
    {
        Ok = 0,
        NotReady = 1,
        Closed = 2,
        Unknown = 3,
        Maxed = 4,
        RequirementMissing = 5,
        Insufficient = 6,
    }

    /// <summary>Una norma permanente con su rango adoptado.</summary>
    public sealed class DoctrineTreeNode
    {
        internal DoctrineTreeNode(DoctrineTreeDefinition definition, DoctrineTreeDefinition branch, int index)
        {
            Definition = definition;
            Branch = branch;
            Index = index;
        }

        public DoctrineTreeDefinition Definition { get; }

        public DoctrineTreeDefinition Branch { get; }

        public int Index { get; }

        public string Id => Definition.Id;

        public string Name => Definition.Name;

        public int Ranks => Definition.Ranks;

        /// <summary>Rango adoptado (0 = ninguno).</summary>
        public int Rank { get; internal set; }

        /// <summary>Rango recibido de campañas anteriores al abrir esta.</summary>
        public int InheritedRank { get; internal set; }

        /// <summary>Campaña en que se adoptó el primer rango (0 = ninguna).</summary>
        public int AdoptedCampaign { get; internal set; }

        /// <summary>Campaña en que se adoptó el último rango.</summary>
        public int LastCampaign { get; internal set; }

        /// <summary>Artículos invertidos en esta norma en todas las campañas.</summary>
        public int Spent { get; internal set; }

        public bool Maxed => Rank >= Ranks;

        /// <summary>Coste del siguiente rango; 0 con todos adoptados.</summary>
        public int NextCost => Maxed ? 0 : Definition.CostOf(Rank + 1);

        /// <summary>"NAME R2/3".</summary>
        public string Title => Name + " R" + Rank.ToString(CultureInfo.InvariantCulture) + "/" + Ranks.ToString(CultureInfo.InvariantCulture);

        /// <summary>El mismo texto que <see cref="Title"/>, compuesto en <paramref name="into"/> (0.0.94).</summary>
        public TextComposer AddTitle(TextComposer into)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            return into.Add(Name).Add(" R").Add(Rank).Add('/').Add(Ranks);
        }
    }

    /// <summary>Línea del diario de la Junta.</summary>
    public sealed class DoctrineTreeEntry
    {
        public long Minute { get; internal set; }

        public string Text { get; internal set; }
    }

    /// <summary>
    /// ÁRBOL PERMANENTE DE DOCTRINA (0.0.62). La Junta de Doctrina invierte expedientes de doctrina del archivo de Base
    /// Central en normas permanentes de <c>tree.json</c>: cada rango adoptado rige desde ese minuto y en todas las
    /// campañas siguientes y no se revoca. Lo invertido sale del archivo, de modo que deja de contar para la
    /// bonificación del Alto Mando y no viaja con el repliegue: el mando elige entre bonificación temporal y norma fija.
    /// <list type="bullet">
    /// <item>Efectos: modificadores por rango como fuente <c>tre:&lt;id&gt;</c>, rehechos al cargar y al heredar.</item>
    /// <item>Acopio: artículos que se entregan en Base Central al abrir cada campaña por rango adoptado (el del rango
    /// recién adoptado, en el acto).</item>
    /// <item>Autorizaciones: concedidas desde el primer minuto de cada campaña (y en el acto al adoptar).</item>
    /// </list>
    /// Las órdenes se cursan con la pestaña DOCTRINA autorizada; con normas heredadas la pestaña abre desde el primer
    /// minuto. El legado del repliegue (<see cref="ILegacyParticipant"/>) pasa los rangos y los totales.
    /// </summary>
    public sealed class DoctrineTreeState : IStateHashContributor, ISaveParticipant, ILegacyParticipant
    {
        public const string Callsign = "JUNTA DE DOCTRINA";

        public const string SourcePrefix = "tre:";

        public const int MaxJournal = 16;

        private readonly ModifierRegistry _modifiers;
        private readonly UnlockState _unlocks;
        private readonly PrestigeState _prestige;
        private readonly ItemId _item;
        private readonly List<DoctrineTreeNode> _nodes = new List<DoctrineTreeNode>();
        private readonly Dictionary<string, DoctrineTreeNode> _byId = new Dictionary<string, DoctrineTreeNode>(StringComparer.Ordinal);
        private readonly List<DoctrineTreeEntry> _journal = new List<DoctrineTreeEntry>();

        public DoctrineTreeState(GameCatalog catalog, EconomyState economy, ModifierRegistry modifiers, UnlockState unlocks, PrestigeState prestige)
        {
            Catalog = Guard.NotNull(catalog, nameof(catalog));
            Economy = economy;
            _modifiers = modifiers;
            _unlocks = unlocks;
            _prestige = prestige;
            Configured = catalog.HasTree && economy != null && economy.Catalog.TryGet(catalog.TreeBoard.Item, out _item);
            if (!Configured) return;
            Board = catalog.TreeBoard;
            for (int i = 0; i < catalog.TreeNodes.Count; i++)
            {
                DoctrineTreeDefinition d = catalog.TreeNodes[i];
                DoctrineTreeDefinition branch;
                catalog.Tree.TryGet(d.Branch, out branch);
                var node = new DoctrineTreeNode(d, branch, _nodes.Count);
                _nodes.Add(node);
                _byId[d.Id] = node;
            }
        }

        public GameCatalog Catalog { get; }

        public EconomyState Economy { get; }

        public bool Configured { get; }

        public DoctrineTreeDefinition Board { get; }

        public IReadOnlyList<DoctrineTreeNode> Nodes => _nodes;

        public IReadOnlyList<DoctrineTreeEntry> Journal => _journal;

        /// <summary>Contador de cambios para el refresco de la vista.</summary>
        public long Revision { get; private set; }

        /// <summary>El sistema ya abrió la campaña (acopio y autorizaciones entregados).</summary>
        public bool Started { get; internal set; }

        /// <summary>La Junta ya dio su parte de sesión en esta campaña.</summary>
        public bool Announced { get; internal set; }

        public long Now { get; internal set; } = -1;

        /// <summary>Artículos invertidos en campañas anteriores.</summary>
        public int PastSpent { get; internal set; }

        /// <summary>Artículos invertidos en esta campaña.</summary>
        public int CampaignSpent { get; internal set; }

        /// <summary>Rangos adoptados en esta campaña.</summary>
        public int CampaignRanks { get; internal set; }

        /// <summary>Rangos recibidos de campañas anteriores.</summary>
        public int InheritedRanks { get; internal set; }

        /// <summary>Acopio entregado al abrir esta campaña, en texto de parte.</summary>
        public string Delivered { get; internal set; } = string.Empty;

        public int TotalSpent => PastSpent + CampaignSpent;

        public int Campaign => _prestige != null && _prestige.Configured ? _prestige.Campaign : 1;

        /// <summary>La pestaña DOCTRINA está autorizada: la Junta admite órdenes.</summary>
        public bool Open => Configured && (_unlocks == null || !_unlocks.Definitions.Contains(DoctrineState.UnlockId) || _unlocks.IsUnlocked(DoctrineState.UnlockId));

        /// <summary>Artículos en el archivo de Base Central que la Junta puede invertir.</summary>
        public double Held => Configured ? Economy.Base.Get(_item) : 0;

        public string ItemName => Configured ? Economy.Catalog[_item].Name : string.Empty;

        public string ItemAbbr => Configured ? Economy.Catalog[_item].Abbreviation : string.Empty;

        public DoctrineTreeNode Find(string id)
        {
            DoctrineTreeNode n;
            return id != null && _byId.TryGetValue(id, out n) ? n : null;
        }

        /// <summary>Rangos adoptados en todo el árbol.</summary>
        public int RanksAdopted()
        {
            int n = 0;
            for (int i = 0; i < _nodes.Count; i++) n += _nodes[i].Rank;
            return n;
        }

        public int RanksTotal()
        {
            int n = 0;
            for (int i = 0; i < _nodes.Count; i++) n += _nodes[i].Ranks;
            return n;
        }

        /// <summary>Normas con al menos un rango.</summary>
        public int NodesAdopted()
        {
            int n = 0;
            for (int i = 0; i < _nodes.Count; i++) if (_nodes[i].Rank > 0) n++;
            return n;
        }

        /// <summary>Coste en artículos de llevar todo el árbol al tope desde el estado actual.</summary>
        public int RemainingCost()
        {
            int n = 0;
            for (int i = 0; i < _nodes.Count; i++)
                for (int r = _nodes[i].Rank + 1; r <= _nodes[i].Ranks; r++) n += _nodes[i].Definition.CostOf(r);
            return n;
        }

        public bool RequirementsMet(DoctrineTreeNode n)
        {
            if (n == null) return false;
            for (int i = 0; i < n.Definition.Requires.Count; i++)
            {
                DoctrineTreeRequirement q = n.Definition.Requires[i];
                DoctrineTreeNode r = Find(q.Node);
                if (r == null || r.Rank < q.Rank) return false;
            }

            return true;
        }

        /// <summary>Requisitos que faltan: "MÉTODO DE REDACCIÓN R1".</summary>
        public string MissingRequirements(DoctrineTreeNode n)
        {
            var sb = new StringBuilder();
            for (int i = 0; n != null && i < n.Definition.Requires.Count; i++)
            {
                DoctrineTreeRequirement q = n.Definition.Requires[i];
                DoctrineTreeNode r = Find(q.Node);
                if (r != null && r.Rank >= q.Rank) continue;
                sb.Append(sb.Length == 0 ? string.Empty : ", ").Append(r != null ? r.Name : q.Node).Append(" R").Append(q.Rank.ToString(CultureInfo.InvariantCulture));
            }

            return sb.ToString();
        }

        /// <summary>El mismo texto que <see cref="MissingRequirements"/>, compuesto en <paramref name="into"/> (0.0.94).</summary>
        public TextComposer AddMissingRequirements(TextComposer into, DoctrineTreeNode n)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            bool first = true;
            for (int i = 0; n != null && i < n.Definition.Requires.Count; i++)
            {
                DoctrineTreeRequirement q = n.Definition.Requires[i];
                DoctrineTreeNode r = Find(q.Node);
                if (r != null && r.Rank >= q.Rank) continue;
                if (!first) into.Add(", ");
                into.Add(r != null ? r.Name : q.Node).Add(" R").Add(q.Rank);
                first = false;
            }

            return into;
        }

        public DoctrineTreeStatus StatusOf(DoctrineTreeNode n)
        {
            if (n.Maxed) return DoctrineTreeStatus.Maxed;
            if (!RequirementsMet(n)) return DoctrineTreeStatus.Locked;
            return Held + 1e-9 >= n.NextCost ? DoctrineTreeStatus.Available : DoctrineTreeStatus.Short;
        }

        public int CountOf(DoctrineTreeStatus status)
        {
            int c = 0;
            for (int i = 0; i < _nodes.Count; i++) if (StatusOf(_nodes[i]) == status) c++;
            return c;
        }

        /// <summary>Se puede adoptar el siguiente rango; si no, el motivo en texto de parte.</summary>
        public DoctrineTreeResult CanAdopt(DoctrineTreeNode n, out string detail)
        {
            detail = string.Empty;
            if (!Configured)
            {
                detail = "SIN JUNTA DE DOCTRINA";
                return DoctrineTreeResult.NotReady;
            }

            if (n == null)
            {
                detail = "NORMA NO CATALOGADA";
                return DoctrineTreeResult.Unknown;
            }

            if (!Open)
            {
                detail = "OFICINA DE DOCTRINA SIN CONSTITUIR";
                return DoctrineTreeResult.Closed;
            }

            if (n.Maxed)
            {
                detail = "TODOS SUS RANGOS ADOPTADOS";
                return DoctrineTreeResult.Maxed;
            }

            if (!RequirementsMet(n))
            {
                detail = "REQUIERE " + MissingRequirements(n);
                return DoctrineTreeResult.RequirementMissing;
            }

            if (Held + 1e-9 < n.NextCost)
            {
                detail = "EL ARCHIVO TIENE " + Number(Held) + " " + ItemAbbr + "; EL RANGO " + (n.Rank + 1) + " CUESTA " + n.NextCost;
                return DoctrineTreeResult.Insufficient;
            }

            return DoctrineTreeResult.Ok;
        }

        /// <summary>
        /// Lo mismo que <see cref="CanAdopt(DoctrineTreeNode, out string)"/>, con el motivo compuesto detrás de lo que ya
        /// tenga <paramref name="detail"/> (0.0.94); si se puede adoptar, no escribe nada.
        /// </summary>
        public DoctrineTreeResult CanAdopt(DoctrineTreeNode n, TextComposer detail)
        {
            if (detail == null) throw new ArgumentNullException(nameof(detail));
            if (!Configured)
            {
                detail.Add("SIN JUNTA DE DOCTRINA");
                return DoctrineTreeResult.NotReady;
            }

            if (n == null)
            {
                detail.Add("NORMA NO CATALOGADA");
                return DoctrineTreeResult.Unknown;
            }

            if (!Open)
            {
                detail.Add("OFICINA DE DOCTRINA SIN CONSTITUIR");
                return DoctrineTreeResult.Closed;
            }

            if (n.Maxed)
            {
                detail.Add("TODOS SUS RANGOS ADOPTADOS");
                return DoctrineTreeResult.Maxed;
            }

            if (!RequirementsMet(n))
            {
                AddMissingRequirements(detail.Add("REQUIERE "), n);
                return DoctrineTreeResult.RequirementMissing;
            }

            if (Held + 1e-9 < n.NextCost)
            {
                AddNumber(detail.Add("EL ARCHIVO TIENE "), Held).Add(' ').Add(ItemAbbr).Add("; EL RANGO ").Add(n.Rank + 1).Add(" CUESTA ").Add(n.NextCost);
                return DoctrineTreeResult.Insufficient;
            }

            return DoctrineTreeResult.Ok;
        }

        // ---------------------------------------------------------------- Textos de parte

        /// <summary>Efectos de un rango dado: "VIGILANCIA +6 %"; vacío sin efectos.</summary>
        public static string EffectText(DoctrineTreeDefinition d, int rank)
        {
            if (d.Effects.Count == 0 || rank <= 0) return string.Empty;
            var sb = new StringBuilder();
            for (int i = 0; i < d.Effects.Count; i++)
            {
                StatModifier m = d.Effects[i].Scaled(rank);
                string value;
                switch (m.Kind)
                {
                    case ModifierKind.Add:
                        value = (m.Value >= 0 ? "+" : "−") + Math.Abs(m.Value).ToString("0.##", CultureInfo.InvariantCulture);
                        break;
                    case ModifierKind.Percent:
                        value = Signed(m.Value);
                        break;
                    default:
                        value = Signed(m.Value - 1);
                        break;
                }

                sb.Append(sb.Length == 0 ? string.Empty : " · ").Append(d.Label).Append(' ').Append(value);
            }

            return sb.ToString();
        }

        /// <summary>El mismo texto que <see cref="EffectText"/>, compuesto en <paramref name="into"/> (0.0.94).</summary>
        public static TextComposer AddEffectText(TextComposer into, DoctrineTreeDefinition d, int rank)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            if (d.Effects.Count == 0 || rank <= 0) return into;
            for (int i = 0; i < d.Effects.Count; i++)
            {
                StatModifier m = d.Effects[i].Scaled(rank);
                if (i > 0) into.Add(" · ");
                into.Add(d.Label).Add(' ');
                switch (m.Kind)
                {
                    case ModifierKind.Add:
                        into.Add(m.Value >= 0 ? "+" : "−").Add(Math.Abs(m.Value), "0.##");
                        break;
                    case ModifierKind.Percent:
                        AddSigned(into, m.Value);
                        break;
                    default:
                        AddSigned(into, m.Value - 1);
                        break;
                }
            }

            return into;
        }

        private static string Signed(double fraction)
        {
            return (fraction >= 0 ? "+" : "−") + (Math.Abs(fraction) * 100).ToString("0.#", CultureInfo.InvariantCulture) + " %";
        }

        private static TextComposer AddSigned(TextComposer into, double fraction) => into.Add(fraction >= 0 ? "+" : "−").Add(Math.Abs(fraction) * 100, "0.#").Add(" %");

        /// <summary>Acopio de un rango dado: "450 CHATARRA, 30 REPUESTOS"; vacío sin acopio.</summary>
        public string StockText(DoctrineTreeDefinition d, int rank)
        {
            if (d.Stock.Count == 0 || rank <= 0) return string.Empty;
            var sb = new StringBuilder();
            for (int i = 0; i < d.Stock.Count; i++)
            {
                ItemId item;
                string name = Economy != null && Economy.Catalog.TryGet(d.Stock[i].Item, out item) ? Economy.Catalog[item].Name : d.Stock[i].Item;
                sb.Append(sb.Length == 0 ? string.Empty : ", ").Append(Number(d.Stock[i].Amount * rank)).Append(' ').Append(name);
            }

            return sb.ToString();
        }

        /// <summary>El mismo texto que <see cref="StockText"/>, compuesto en <paramref name="into"/> (0.0.94).</summary>
        public TextComposer AddStockText(TextComposer into, DoctrineTreeDefinition d, int rank)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            if (d.Stock.Count == 0 || rank <= 0) return into;
            for (int i = 0; i < d.Stock.Count; i++)
            {
                ItemId item;
                string name = Economy != null && Economy.Catalog.TryGet(d.Stock[i].Item, out item) ? Economy.Catalog[item].Name : d.Stock[i].Item;
                if (i > 0) into.Add(", ");
                AddNumber(into, d.Stock[i].Amount * rank).Add(' ').Add(name);
            }

            return into;
        }

        /// <summary>Autorizaciones: "PRENSA DE CALIBRE DE FUSIL, LÍNEAS DE PRENSA AUTOMÁTICAS".</summary>
        public string UnlockText(DoctrineTreeDefinition d)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < d.Unlocks.Count; i++)
            {
                UnlockDefinition u;
                string name = _unlocks != null && _unlocks.Definitions.TryGet(d.Unlocks[i], out u) ? u.Name : d.Unlocks[i];
                sb.Append(sb.Length == 0 ? string.Empty : ", ").Append(name);
            }

            return sb.ToString();
        }

        /// <summary>El mismo texto que <see cref="UnlockText"/>, compuesto en <paramref name="into"/> (0.0.94).</summary>
        public TextComposer AddUnlockText(TextComposer into, DoctrineTreeDefinition d)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            for (int i = 0; i < d.Unlocks.Count; i++)
            {
                UnlockDefinition u;
                if (i > 0) into.Add(", ");
                into.Add(_unlocks != null && _unlocks.Definitions.TryGet(d.Unlocks[i], out u) ? u.Name : d.Unlocks[i]);
            }

            return into;
        }

        /// <summary>Lo que rige con el rango dado, en una línea de parte.</summary>
        public string Measures(DoctrineTreeDefinition d, int rank)
        {
            var parts = new List<string>(3);
            string e = EffectText(d, rank);
            if (e.Length > 0) parts.Add(e);
            string s = StockText(d, rank);
            if (s.Length > 0) parts.Add("ACOPIO AL ABRIR CADA CAMPAÑA: " + s);
            if (d.Unlocks.Count > 0 && rank > 0) parts.Add("AUTORIZADAS DESDE EL PRIMER MINUTO: " + UnlockText(d));
            return string.Join(" · ", parts.ToArray());
        }

        /// <summary>El mismo texto que <see cref="Measures"/>, compuesto en <paramref name="into"/> sin listas ni cadenas (0.0.94).</summary>
        public TextComposer AddMeasures(TextComposer into, DoctrineTreeDefinition d, int rank)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            int start = into.Length;
            AddEffectText(into, d, rank);
            if (d.Stock.Count > 0 && rank > 0)
            {
                if (into.Length > start) into.Add(" · ");
                AddStockText(into.Add("ACOPIO AL ABRIR CADA CAMPAÑA: "), d, rank);
            }

            if (d.Unlocks.Count > 0 && rank > 0)
            {
                if (into.Length > start) into.Add(" · ");
                AddUnlockText(into.Add("AUTORIZADAS DESDE EL PRIMER MINUTO: "), d);
            }

            return into;
        }

        /// <summary>Normas en vigor: "VIGILANCIA +6 % · ACOPIO AL ABRIR …"; "NINGUNA" sin rangos.</summary>
        public string InForce()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < _nodes.Count; i++)
            {
                DoctrineTreeNode n = _nodes[i];
                if (n.Rank <= 0) continue;
                sb.Append(sb.Length == 0 ? string.Empty : "; ").Append(n.Title).Append(": ").Append(Measures(n.Definition, n.Rank));
            }

            return sb.Length == 0 ? "NINGUNA" : sb.ToString();
        }

        public static string Number(double v)
        {
            return Math.Abs(v - Math.Round(v)) < 1e-6 ? Math.Round(v).ToString("0", CultureInfo.InvariantCulture) : v.ToString("0.#", CultureInfo.InvariantCulture);
        }

        /// <summary>El mismo texto que <see cref="Number"/>, compuesto en <paramref name="into"/> (0.0.94).</summary>
        public static TextComposer AddNumber(TextComposer into, double v)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            return Math.Abs(v - Math.Round(v)) < 1e-6 ? into.Add(Math.Round(v), "0") : into.Add(v, "0.#");
        }

        public static string Source(string nodeId) => SourcePrefix + nodeId;

        // ---------------------------------------------------------------- Mutaciones

        internal void Touch() => Revision++;

        internal void Note(long minute, string text)
        {
            _journal.Insert(0, new DoctrineTreeEntry { Minute = minute, Text = text });
            while (_journal.Count > MaxJournal) _journal.RemoveAt(_journal.Count - 1);
        }

        /// <summary>Adopta el siguiente rango: descuenta el coste del archivo y pone en vigor sus efectos. Devuelve el coste.</summary>
        internal int Adopt(DoctrineTreeNode n)
        {
            int cost = n.NextCost;
            Economy.Base.Remove(_item, cost);
            n.Rank++;
            n.Spent += cost;
            if (n.AdoptedCampaign == 0) n.AdoptedCampaign = Campaign;
            n.LastCampaign = Campaign;
            CampaignSpent += cost;
            CampaignRanks++;
            Apply(n);
            Touch();
            return cost;
        }

        /// <summary>Entrega el acopio de los rangos dados de una norma en Base Central; devuelve el texto de lo entregado.</summary>
        internal string Deliver(DoctrineTreeDefinition d, int ranks)
        {
            if (d.Stock.Count == 0 || ranks <= 0) return string.Empty;
            var sb = new StringBuilder();
            for (int i = 0; i < d.Stock.Count; i++)
            {
                ItemId item;
                if (!Economy.Catalog.TryGet(d.Stock[i].Item, out item)) continue;
                double added = Economy.Base.Add(item, d.Stock[i].Amount * ranks);
                sb.Append(sb.Length == 0 ? string.Empty : ", ").Append(Number(added)).Append(' ').Append(Economy.Catalog[item].Name);
            }

            return sb.ToString();
        }

        /// <summary>Concede las autorizaciones de la norma; devuelve cuántas eran nuevas.</summary>
        internal int Grant(DoctrineTreeDefinition d)
        {
            if (_unlocks == null) return 0;
            int n = 0;
            for (int i = 0; i < d.Unlocks.Count; i++)
                if (_unlocks.Definitions.Contains(d.Unlocks[i]) && _unlocks.GrantSilently(d.Unlocks[i])) n++;
            return n;
        }

        /// <summary>Autoriza la pestaña DOCTRINA sin condiciones (normas heredadas).</summary>
        internal void OpenTab()
        {
            if (_unlocks != null && _unlocks.Definitions.Contains(DoctrineState.UnlockId)) _unlocks.GrantSilently(DoctrineState.UnlockId);
        }

        private void Apply(DoctrineTreeNode n)
        {
            if (_modifiers == null) return;
            if (n.Rank <= 0 || n.Definition.Effects.Count == 0)
            {
                _modifiers.ClearSource(Source(n.Id));
                return;
            }

            var list = new StatModifier[n.Definition.Effects.Count];
            for (int i = 0; i < list.Length; i++) list[i] = n.Definition.Effects[i].Scaled(n.Rank);
            _modifiers.SetSource(Source(n.Id), list);
        }

        /// <summary>Rehace todas las fuentes <c>tre:</c> desde los rangos.</summary>
        public void ApplyAll()
        {
            if (_modifiers == null) return;
            _modifiers.ClearSourcesWithPrefix(SourcePrefix);
            for (int i = 0; i < _nodes.Count; i++) if (_nodes[i].Rank > 0) Apply(_nodes[i]);
        }

        // ---------------------------------------------------------------- Legado del repliegue

        public string LegacyKey => "prog.tree";

        public JsonObject CaptureLegacy()
        {
            if (!Configured) return null;
            var ranks = new JsonArray();
            for (int i = 0; i < _nodes.Count; i++)
            {
                DoctrineTreeNode n = _nodes[i];
                if (n.Rank > 0) ranks.Add(new JsonObject().Set("id", n.Id).Set("r", n.Rank).Set("ac", n.AdoptedCampaign).Set("lc", n.LastCampaign).Set("sp", n.Spent));
            }

            return new JsonObject().Set("ranks", ranks).Set("spent", TotalSpent);
        }

        /// <summary>Recibe los rangos de campañas anteriores: rigen desde el primer minuto de esta.</summary>
        public void ApplyLegacy(JsonObject legacy)
        {
            if (!Configured || legacy == null) return;
            PastSpent = Math.Max(0, legacy.GetInt("spent", 0));
            InheritedRanks = 0;
            JsonArray ranks = legacy.GetArray("ranks", true);
            for (int i = 0; ranks != null && i < ranks.Count; i++)
            {
                JsonObject o = ranks[i].AsObject();
                DoctrineTreeNode n = Find(o.GetString("id", string.Empty));
                if (n == null || n.Rank > 0) continue;
                n.Rank = Math.Max(0, Math.Min(n.Ranks, o.GetInt("r", 0)));
                if (n.Rank == 0) continue;
                n.InheritedRank = n.Rank;
                n.AdoptedCampaign = Math.Max(1, o.GetInt("ac", 1));
                n.LastCampaign = Math.Max(n.AdoptedCampaign, o.GetInt("lc", n.AdoptedCampaign));
                n.Spent = Math.Max(0, o.GetInt("sp", 0));
                InheritedRanks += n.Rank;
            }

            ApplyAll();
            Touch();
        }

        // ---------------------------------------------------------------- Guardado

        public string SaveKey => "prog.tree";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            if (!Configured) return root;
            root.Set("started", Started).Set("announced", Announced).Set("now", Now).Set("pastSpent", PastSpent).Set("spent", CampaignSpent)
                .Set("ranks", CampaignRanks).Set("inherited", InheritedRanks).Set("delivered", Delivered);
            var nodes = new JsonArray();
            for (int i = 0; i < _nodes.Count; i++)
            {
                DoctrineTreeNode n = _nodes[i];
                if (n.Rank <= 0) continue;
                nodes.Add(new JsonObject().Set("id", n.Id).Set("r", n.Rank).Set("ir", n.InheritedRank).Set("ac", n.AdoptedCampaign).Set("lc", n.LastCampaign).Set("sp", n.Spent));
            }

            root.Set("nodes", nodes);
            var journal = new JsonArray();
            for (int i = 0; i < _journal.Count; i++) journal.Add(new JsonObject().Set("m", _journal[i].Minute).Set("x", _journal[i].Text));
            root.Set("log", journal);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            for (int i = 0; i < _nodes.Count; i++)
            {
                DoctrineTreeNode n = _nodes[i];
                n.Rank = 0;
                n.InheritedRank = 0;
                n.AdoptedCampaign = 0;
                n.LastCampaign = 0;
                n.Spent = 0;
            }

            _journal.Clear();
            Started = state.GetBool("started", false);
            Announced = state.GetBool("announced", false);
            Now = state.GetLong("now", -1);
            PastSpent = Math.Max(0, state.GetInt("pastSpent", 0));
            CampaignSpent = Math.Max(0, state.GetInt("spent", 0));
            CampaignRanks = Math.Max(0, state.GetInt("ranks", 0));
            InheritedRanks = Math.Max(0, state.GetInt("inherited", 0));
            Delivered = state.GetString("delivered", string.Empty);
            JsonArray nodes = state.GetArray("nodes", true);
            for (int i = 0; nodes != null && i < nodes.Count; i++)
            {
                JsonObject o = nodes[i].AsObject();
                DoctrineTreeNode n = Find(o.GetString("id", string.Empty));
                if (n == null)
                {
                    context?.Warn("JUNTA DE DOCTRINA: NORMA RETIRADA DEL CATÁLOGO " + o.GetString("id", string.Empty) + ".");
                    continue;
                }

                n.Rank = Math.Max(0, Math.Min(n.Ranks, o.GetInt("r", 0)));
                n.InheritedRank = Math.Max(0, Math.Min(n.Rank, o.GetInt("ir", 0)));
                n.AdoptedCampaign = n.Rank > 0 ? Math.Max(1, o.GetInt("ac", 1)) : 0;
                n.LastCampaign = n.Rank > 0 ? Math.Max(n.AdoptedCampaign, o.GetInt("lc", n.AdoptedCampaign)) : 0;
                n.Spent = Math.Max(0, o.GetInt("sp", 0));
            }

            JsonArray journal = state.GetArray("log", true);
            for (int i = 0; journal != null && i < journal.Count && i < MaxJournal; i++)
            {
                JsonObject o = journal[i].AsObject();
                _journal.Add(new DoctrineTreeEntry { Minute = o.GetLong("m", 0), Text = o.GetString("x", string.Empty) });
            }

            ApplyAll();
            Touch();
        }

        public void WriteStateHash(StateHasher hasher)
        {
            if (!Configured) return;
            hasher.Add(Started).Add(Announced).Add(Now).Add(PastSpent).Add(CampaignSpent).Add(CampaignRanks).Add(InheritedRanks);
            for (int i = 0; i < _nodes.Count; i++)
            {
                DoctrineTreeNode n = _nodes[i];
                hasher.Add(n.Rank).Add(n.InheritedRank).Add(n.AdoptedCampaign).Add(n.LastCampaign).Add(n.Spent);
            }
        }
    }
}
