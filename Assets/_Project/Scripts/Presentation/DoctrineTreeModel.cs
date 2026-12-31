using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy.Personnel;
using Retaguardia.Progression.Doctrine;
using Retaguardia.Progression.Prestige;

namespace Retaguardia.Presentation
{
    /// <summary>Una norma permanente en la pestaña DOCTRINA (0.0.62).</summary>
    public sealed class DoctrineTreeNodeRow
    {
        public string Id { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        /// <summary>"R1/3".</summary>
        public string RankText { get; internal set; } = string.Empty;

        public int Rank { get; internal set; }

        public int Ranks { get; internal set; }

        public DoctrineTreeStatus Status { get; internal set; }

        /// <summary>"ADOPTABLE" · "ARCHIVO INSUFICIENTE: FALTAN 2 EXD" · "REQUIERE OFICIALES DE ESTADO MAYOR R1" · "RANGOS COMPLETOS".</summary>
        public string StatusText { get; internal set; } = string.Empty;

        /// <summary>Rangos adoptados sobre el total (0–1).</summary>
        public double Fill { get; internal set; }

        /// <summary>"EN VIGOR: VIGILANCIA +6 % · CAMPAÑA 1" o "SIN ADOPTAR".</summary>
        public string CurrentText { get; internal set; } = string.Empty;

        /// <summary>"RANGO 3: VIGILANCIA +9 % · 9 EXD" o vacío si está completa.</summary>
        public string NextText { get; internal set; } = string.Empty;

        /// <summary>"REQUIERE OFICIALES DE ESTADO MAYOR R1" para las de segundo nivel, vacío si no tiene requisitos.</summary>
        public string RequiresText { get; internal set; } = string.Empty;

        public bool CanAdopt { get; internal set; }

        /// <summary>"ADOPTAR R2 · 6 EXD".</summary>
        public string AdoptLabel { get; internal set; } = "ADOPTAR";

        /// <summary>Por qué no se puede adoptar (vacío si se puede).</summary>
        public string AdoptDetail { get; internal set; } = string.Empty;

        public bool Inherited { get; internal set; }
    }

    /// <summary>Una rama del árbol permanente.</summary>
    public sealed class DoctrineTreeBranchRow
    {
        internal readonly List<DoctrineTreeNodeRow> NodeList = new List<DoctrineTreeNodeRow>();

        public string Id { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        /// <summary>"EM · MANDO Y ESTADO MAYOR · 3 DE 10 RANGOS".</summary>
        public string Text { get; internal set; } = string.Empty;

        public double Fill { get; internal set; }

        public IReadOnlyList<DoctrineTreeNodeRow> Nodes => NodeList;
    }

    /// <summary>
    /// Árbol permanente de la pestaña DOCTRINA (0.0.62): Junta de Doctrina con el archivo que se puede invertir, los
    /// rangos adoptados y su efecto sobre la bonificación del archivo; campaña, acopio entregado y legado; ramas con sus
    /// normas (rango, situación, lo que rige, el siguiente rango con su coste y ADOPTAR); normas en vigor, diario y
    /// totales. Solo lee <see cref="DoctrineTreeState"/> y <see cref="PrestigeState"/>; la orden se encola con
    /// <see cref="Adopt"/>.
    /// </summary>
    public sealed class DoctrineTreeModel
    {
        private readonly List<DoctrineTreeBranchRow> _branches = new List<DoctrineTreeBranchRow>();
        private readonly List<string> _inForce = new List<string>();
        private readonly List<string> _journal = new List<string>();
        private readonly Dictionary<string, DoctrineTreeNodeRow> _rows = new Dictionary<string, DoctrineTreeNodeRow>(StringComparer.Ordinal);
        private readonly RefreshGate _gate = new RefreshGate();
        private string _shape;

        public bool Visible { get; private set; }

        /// <summary>La Junta admite órdenes (pestaña autorizada).</summary>
        public bool Open { get; private set; }

        /// <summary>"JUNTA DE DOCTRINA: 12 EXD EN EL ARCHIVO".</summary>
        public string BoardText { get; private set; } = string.Empty;

        /// <summary>"7 DE 32 RANGOS EN 4 DE 14 NORMAS · ADOPTABLES 3 · ARCHIVO INSUFICIENTE 5 · BLOQUEADAS 6".</summary>
        public string SummaryText { get; private set; } = string.Empty;

        public double Fill { get; private set; }

        /// <summary>"BONIFICACIÓN DEL ARCHIVO: CUENTAN 12 DE 12 EXD (TOPE 40). CADA EXPEDIENTE INVERTIDO DEJA DE CONTAR."</summary>
        public string BonusText { get; private set; } = string.Empty;

        /// <summary>"CAMPAÑA 2 · 5 RANGOS HEREDADOS · 2 ADOPTADOS EN ESTA CAMPAÑA".</summary>
        public string CampaignText { get; private set; } = string.Empty;

        /// <summary>"ACOPIO ENTREGADO AL ABRIR LA CAMPAÑA: 300 CHATARRA, 20 REPUESTOS" o vacío.</summary>
        public string DeliveredText { get; private set; } = string.Empty;

        /// <summary>"LO ADOPTADO NO SE REVOCA Y PASA A CADA CAMPAÑA NUEVA…".</summary>
        public string LegacyText { get; private set; } = string.Empty;

        /// <summary>"INVERTIDOS EN ESTA CAMPAÑA: 8 EXD · EN TOTAL: 20 EXD · PARA COMPLETAR EL ÁRBOL: 210 EXD".</summary>
        public string Totals { get; private set; } = string.Empty;

        public IReadOnlyList<DoctrineTreeBranchRow> Branches => _branches;

        /// <summary>"OFICIALES DE ESTADO MAYOR R1/2 · OFICIALES DE DOCTRINA +1 · DESDE LA CAMPAÑA 1".</summary>
        public IReadOnlyList<string> InForce => _inForce;

        public IReadOnlyList<string> Journal => _journal;

        /// <summary>Respuesta a la última orden desde la consola.</summary>
        public string Feedback { get; set; } = string.Empty;

        public DoctrineTreeNodeRow Find(string id)
        {
            DoctrineTreeNodeRow r;
            return id != null && _rows.TryGetValue(id, out r) ? r : null;
        }

        /// <summary>Forma del panel para la vista; se guarda hasta que el panel recompone (0.0.77).</summary>
        public string Shape()
        {
            if (_shape != null) return _shape;
            int nodes = 0;
            for (int i = 0; i < _branches.Count; i++) nodes += _branches[i].NodeList.Count;
            return _shape = Visible + ":" + _branches.Count + ":" + nodes + ":" + _inForce.Count + ":" + _journal.Count;
        }

        public void Refresh(GameManager game)
        {
            DoctrineTreeState s;
            if (game == null || !game.Context.Services.TryGet(out s) || !s.Configured)
            {
                if (Visible) _shape = null;
                Visible = false;
                _branches.Clear();
                _inForce.Clear();
                _journal.Clear();
                _rows.Clear();
                _gate.Reset();
                return;
            }

            PrestigeState prestige;
            game.Context.Services.TryGet(out prestige);
            Visible = true;
            // Puerta de refresco (0.0.77): la firma común de investigación y doctrina.
            _gate.Begin(game);
            DoctrineSignature.Add(_gate, game.Context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            _shape = null;
            Open = s.Open;
            string abbr = s.ItemAbbr;
            int ranks = s.RanksAdopted(), total = s.RanksTotal();
            BoardText = s.Board.Name + ": " + DoctrineTreeState.Number(s.Held) + " " + abbr + " EN EL ARCHIVO";
            SummaryText = ranks + " DE " + total + " RANGOS EN " + s.NodesAdopted() + " DE " + s.Nodes.Count + " NORMAS · ADOPTABLES " + s.CountOf(DoctrineTreeStatus.Available)
                + " · ARCHIVO INSUFICIENTE " + s.CountOf(DoctrineTreeStatus.Short) + " · BLOQUEADAS " + s.CountOf(DoctrineTreeStatus.Locked);
            Fill = total > 0 ? (double)ranks / total : 0;
            BonusText = prestige != null && prestige.Configured
                ? "BONIFICACIÓN DEL ARCHIVO: CUENTAN " + prestige.Counted + " EXPEDIENTES (TOPE " + prestige.Regroup.BonusCap + "). CADA EXPEDIENTE INVERTIDO SALE DEL ARCHIVO, DEJA DE CONTAR Y NO PASA CON EL REPLIEGUE."
                : "CADA EXPEDIENTE INVERTIDO SALE DEL ARCHIVO.";
            CampaignText = "CAMPAÑA " + s.Campaign + " · " + (s.InheritedRanks > 0 ? s.InheritedRanks + (s.InheritedRanks == 1 ? " RANGO HEREDADO" : " RANGOS HEREDADOS") : "SIN NORMAS HEREDADAS")
                + " · " + s.CampaignRanks + (s.CampaignRanks == 1 ? " ADOPTADO" : " ADOPTADOS") + " EN ESTA CAMPAÑA";
            DeliveredText = s.Delivered.Length > 0 ? "ACOPIO ENTREGADO AL ABRIR LA CAMPAÑA: " + s.Delivered : string.Empty;
            LegacyText = Open
                ? "LO ADOPTADO NO SE REVOCA: RIGE DESDE ESE MINUTO Y EN CADA CAMPAÑA NUEVA, CON SU ACOPIO Y SUS AUTORIZACIONES DESDE EL PRIMER MINUTO."
                : "LA JUNTA ADMITE ÓRDENES CON LA OFICINA DE DOCTRINA CONSTITUIDA.";
            Totals = "INVERTIDOS EN ESTA CAMPAÑA: " + s.CampaignSpent + " " + abbr + " · EN TOTAL: " + s.TotalSpent + " " + abbr + " · PARA COMPLETAR EL ÁRBOL: " + s.RemainingCost() + " " + abbr;

            BuildBranches(s);

            _inForce.Clear();
            for (int i = 0; i < s.Nodes.Count; i++)
            {
                DoctrineTreeNode n = s.Nodes[i];
                if (n.Rank > 0) _inForce.Add(n.Title + " · " + s.Measures(n.Definition, n.Rank) + " · DESDE LA CAMPAÑA " + n.AdoptedCampaign);
            }

            _journal.Clear();
            for (int i = 0; i < s.Journal.Count; i++) _journal.Add(RearPersonnelState.When(s.Journal[i].Minute) + " · " + s.Journal[i].Text);
        }

        private void BuildBranches(DoctrineTreeState s)
        {
            IReadOnlyList<DoctrineTreeDefinition> branches = s.Catalog.TreeBranches;
            if (_branches.Count != branches.Count) _branches.Clear();
            if (_branches.Count == 0)
            {
                _rows.Clear();
                for (int i = 0; i < branches.Count; i++) _branches.Add(new DoctrineTreeBranchRow { Id = branches[i].Id });
                for (int i = 0; i < s.Nodes.Count; i++)
                {
                    DoctrineTreeNode n = s.Nodes[i];
                    var row = new DoctrineTreeNodeRow { Id = n.Id };
                    _rows[n.Id] = row;
                    for (int k = 0; k < _branches.Count; k++)
                        if (_branches[k].Id == n.Definition.Branch) _branches[k].NodeList.Add(row);
                }
            }

            for (int k = 0; k < _branches.Count; k++)
            {
                DoctrineTreeBranchRow b = _branches[k];
                DoctrineTreeDefinition d = branches[k];
                int done = 0, all = 0;
                for (int i = 0; i < b.NodeList.Count; i++)
                {
                    DoctrineTreeNode n = s.Find(b.NodeList[i].Id);
                    NodeRow(s, n, b.NodeList[i]);
                    done += n.Rank;
                    all += n.Ranks;
                }

                b.Name = d.Name;
                b.Fill = all > 0 ? (double)done / all : 0;
                b.Text = d.Abbr + " · " + d.Name + " · " + done + " DE " + all + " RANGOS";
            }
        }

        private static void NodeRow(DoctrineTreeState s, DoctrineTreeNode n, DoctrineTreeNodeRow row)
        {
            DoctrineTreeDefinition d = n.Definition;
            row.Name = d.Name;
            row.Rank = n.Rank;
            row.Ranks = n.Ranks;
            row.RankText = "R" + n.Rank.ToString(CultureInfo.InvariantCulture) + "/" + n.Ranks.ToString(CultureInfo.InvariantCulture);
            row.Status = s.StatusOf(n);
            row.Fill = n.Ranks > 0 ? (double)n.Rank / n.Ranks : 0;
            row.Inherited = n.InheritedRank > 0;
            row.CurrentText = n.Rank > 0
                ? "EN VIGOR: " + s.Measures(d, n.Rank) + " · DESDE LA CAMPAÑA " + n.AdoptedCampaign + (n.InheritedRank > 0 ? " · HEREDADA R" + n.InheritedRank : string.Empty)
                : "SIN ADOPTAR";
            row.NextText = n.Maxed ? string.Empty : "RANGO " + (n.Rank + 1) + ": " + s.Measures(d, n.Rank + 1) + " · " + n.NextCost + " " + s.ItemAbbr;
            var req = new System.Text.StringBuilder();
            for (int i = 0; i < d.Requires.Count; i++)
            {
                DoctrineTreeNode r = s.Find(d.Requires[i].Node);
                req.Append(req.Length == 0 ? "REQUIERE " : ", ").Append(r != null ? r.Name : d.Requires[i].Node).Append(" R").Append(d.Requires[i].Rank);
            }

            row.RequiresText = req.ToString();
            string detail;
            DoctrineTreeResult can = s.CanAdopt(n, out detail);
            row.CanAdopt = can == DoctrineTreeResult.Ok;
            row.AdoptDetail = row.CanAdopt ? string.Empty : detail;
            row.AdoptLabel = n.Maxed ? "COMPLETA" : "ADOPTAR R" + (n.Rank + 1) + " · " + n.NextCost + " " + s.ItemAbbr;
            switch (row.Status)
            {
                case DoctrineTreeStatus.Maxed:
                    row.StatusText = "RANGOS COMPLETOS";
                    break;
                case DoctrineTreeStatus.Available:
                    row.StatusText = row.CanAdopt ? "ADOPTABLE" : "ADOPTABLE · " + detail;
                    break;
                case DoctrineTreeStatus.Short:
                    row.StatusText = "ARCHIVO INSUFICIENTE: FALTAN " + DoctrineTreeState.Number(Math.Ceiling(n.NextCost - s.Held - 1e-9)) + " " + s.ItemAbbr;
                    break;
                default:
                    row.StatusText = "REQUIERE " + s.MissingRequirements(n);
                    break;
            }
        }

        // ---------------------------------------------------------------- Órdenes

        public static AdoptDoctrineNodeCommand Adopt(GameManager game, DoctrineTreeNodeRow row)
        {
            if (game == null || row == null) return null;
            var c = new AdoptDoctrineNodeCommand(row.Id);
            game.Enqueue(c);
            return c;
        }
    }
}
