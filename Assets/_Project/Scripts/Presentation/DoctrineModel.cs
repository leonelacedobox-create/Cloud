using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy.Personnel;
using Retaguardia.Progression.Doctrine;

namespace Retaguardia.Presentation
{
    /// <summary>Un expediente de doctrina en la pestaña DOCTRINA (0.0.61).</summary>
    public sealed class DoctrineDocumentRow
    {
        public string Id { get; internal set; } = string.Empty;

        public string Code { get; internal set; } = string.Empty;

        /// <summary>"DOC-IND-1 PROCEDIMIENTO DE PRENSA MANUAL".</summary>
        public string Title { get; internal set; } = string.Empty;

        public int Tier { get; internal set; }

        public DoctrineStatus Status { get; internal set; }

        /// <summary>"CODIFICADO EN LA CAMPAÑA 1" · "EN REDACCIÓN 40 % · 14 H" · "SUSPENDIDO 25 %" · "PRUEBAS REUNIDAS" · "FALTAN PRUEBAS" · "REQUIERE DOC-IND-1".</summary>
        public string StatusText { get; internal set; } = string.Empty;

        /// <summary>"24 H DE REDACCIÓN · +2 EXD AL ARCHIVO".</summary>
        public string CostText { get; internal set; } = string.Empty;

        /// <summary>"PRUEBAS: 18 DE 24 CICLOS DE PRENSA MANUAL EN LA CAMPAÑA".</summary>
        public string EvidenceText { get; internal set; } = string.Empty;

        public double EvidenceFill { get; internal set; }

        /// <summary>Avance de la redacción (0–1); 1 si está codificado.</summary>
        public double Fill { get; internal set; }

        /// <summary>Normas en texto de parte: "TALLER MANUAL +5 %".</summary>
        public string Measures { get; internal set; } = string.Empty;

        /// <summary>Normas con el nombre de cada estadística.</summary>
        public string Effects { get; internal set; } = string.Empty;

        public string Thesis { get; internal set; } = string.Empty;

        public bool Codified { get; internal set; }

        public bool CanDraft { get; internal set; }

        /// <summary>"REDACTAR" o "REANUDAR".</summary>
        public string DraftLabel { get; internal set; } = "REDACTAR";

        /// <summary>Por qué no se puede redactar (vacío si se puede).</summary>
        public string DraftDetail { get; internal set; } = string.Empty;
    }

    /// <summary>Una rama de doctrina y sus expedientes por escalón.</summary>
    public sealed class DoctrineBranchRow
    {
        internal readonly List<DoctrineDocumentRow> DocumentList = new List<DoctrineDocumentRow>();

        public string Id { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        /// <summary>"IND · DOCTRINA INDUSTRIAL · 1 DE 3 CODIFICADOS".</summary>
        public string Text { get; internal set; } = string.Empty;

        public double Fill { get; internal set; }

        public IReadOnlyList<DoctrineDocumentRow> Documents => DocumentList;
    }

    /// <summary>
    /// Pestaña DOCTRINA (0.0.61): Oficina de Doctrina con oficiales y ritmo; mesa de redacción con el expediente en
    /// curso y SUSPENDER; ramas con sus expedientes por escalón (situación, horas, expedientes que ingresa, pruebas de la
    /// campaña, normas, tesis y REDACTAR); doctrina codificada en vigor; último parte, diario y totales entre campañas.
    /// Solo lee <see cref="DoctrineState"/>; las órdenes se encolan con los métodos estáticos.
    /// </summary>
    public sealed class DoctrineModel
    {
        private readonly List<DoctrineBranchRow> _branches = new List<DoctrineBranchRow>();
        private readonly List<string> _inForce = new List<string>();
        private readonly List<string> _journal = new List<string>();
        private readonly Dictionary<string, DoctrineDocumentRow> _rows = new Dictionary<string, DoctrineDocumentRow>(StringComparer.Ordinal);
        private readonly RefreshGate _gate = new RefreshGate();
        private string _shape;

        public bool Visible { get; private set; }

        /// <summary>La oficina está constituida en esta campaña.</summary>
        public bool Open { get; private set; }

        /// <summary>"OFICINA DE DOCTRINA: 2 OFICIALES · 2 H DE REDACCIÓN POR HORA".</summary>
        public string OfficeText { get; private set; } = string.Empty;

        /// <summary>"POR OFICIAL 1 H/H · VELOCIDAD DE REDACCIÓN 100 % · TOPE 6 OFICIALES".</summary>
        public string RateText { get; private set; } = string.Empty;

        /// <summary>"CODIFICADOS 3 DE 12 · EN REDACCIÓN 1 · CON PRUEBAS 2 · FALTAN PRUEBAS 3 · BLOQUEADOS 3".</summary>
        public string SummaryText { get; private set; } = string.Empty;

        public double Fill { get; private set; }

        /// <summary>"EN REDACCIÓN: DOC-IND-1 PROCEDIMIENTO DE PRENSA MANUAL" o "MESA DE REDACCIÓN LIBRE".</summary>
        public string DraftTitle { get; private set; } = string.Empty;

        /// <summary>"40 % · 9.6 DE 24 H · CODIFICACIÓN EN 7.2 H · TALLER MANUAL +5 %".</summary>
        public string DraftText { get; private set; } = string.Empty;

        public double DraftFill { get; private set; }

        public bool CanSuspend { get; private set; }

        /// <summary>Hay expedientes con pruebas y la mesa está libre.</summary>
        public bool Idle { get; private set; }

        /// <summary>"CAMPAÑA 2 · 3 EXPEDIENTES CODIFICADOS RECIBIDOS DE CAMPAÑAS ANTERIORES".</summary>
        public string CampaignText { get; private set; } = string.Empty;

        /// <summary>"LO CODIFICADO PASA A CADA CAMPAÑA NUEVA; EL AVANCE DE REDACCIÓN Y LAS PRUEBAS SE PIERDEN CON EL REPLIEGUE".</summary>
        public string LegacyText { get; private set; } = string.Empty;

        public string ReportTitle { get; private set; } = string.Empty;

        public string ReportText { get; private set; } = string.Empty;

        /// <summary>"EN ESTA CAMPAÑA: 2 CODIFICADOS · 48 H · +5 EXD · 6 H CON LA MESA LIBRE · EN TOTAL: 5 CODIFICADOS · 120 H · +12 EXD".</summary>
        public string Totals { get; private set; } = string.Empty;

        public IReadOnlyList<DoctrineBranchRow> Branches => _branches;

        /// <summary>Normas en vigor: "DOC-IND-1 · TALLER MANUAL +5 % · CAMPAÑA 1".</summary>
        public IReadOnlyList<string> InForce => _inForce;

        public IReadOnlyList<string> Journal => _journal;

        /// <summary>Respuesta a la última orden desde la consola.</summary>
        public string Feedback { get; set; } = string.Empty;

        public DoctrineDocumentRow Find(string id)
        {
            DoctrineDocumentRow r;
            return id != null && _rows.TryGetValue(id, out r) ? r : null;
        }

        /// <summary>Forma del panel para la vista; se guarda hasta que el panel recompone (0.0.91).</summary>
        public string Shape()
        {
            if (_shape != null) return _shape;
            int documents = 0;
            for (int i = 0; i < _branches.Count; i++) documents += _branches[i].DocumentList.Count;
            return _shape = Visible + ":" + _branches.Count + ":" + documents + ":" + _inForce.Count + ":" + _journal.Count;
        }

        public void Refresh(GameManager game)
        {
            DoctrineState s;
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

            Visible = true;
            // Puerta de refresco (0.0.91): la firma común de investigación y doctrina.
            _gate.Begin(game);
            DoctrineSignature.Add(_gate, game.Context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            _shape = null;
            Open = s.Open;
            double rate = s.Rate;
            OfficeText = s.Office.Name + ": " + s.Officers + (s.Officers == 1 ? " OFICIAL" : " OFICIALES") + " · " + DoctrineState.Number(rate) + " H DE REDACCIÓN POR HORA";
            RateText = "POR OFICIAL " + DoctrineState.Number(s.Office.HoursPerOfficer) + " H/H · VELOCIDAD DE REDACCIÓN " + Percent(s.Speed) + " · TOPE " + s.Office.MaxOfficers + " OFICIALES";
            int codified = s.CodifiedCount();
            Fill = s.Documents.Count > 0 ? (double)codified / s.Documents.Count : 0;
            int ready = s.CountOf(DoctrineStatus.Available) + s.CountOf(DoctrineStatus.Suspended);
            SummaryText = "CODIFICADOS " + codified + " DE " + s.Documents.Count + " · EN REDACCIÓN " + s.CountOf(DoctrineStatus.Drafting) + " · CON PRUEBAS " + ready
                + " · FALTAN PRUEBAS " + s.CountOf(DoctrineStatus.Gathering) + " · BLOQUEADOS " + s.CountOf(DoctrineStatus.Locked);

            DoctrineDocument d = s.Drafting;
            Idle = Open && d == null && ready > 0;
            CanSuspend = d != null;
            if (d != null)
            {
                DraftTitle = "EN REDACCIÓN: " + d.Title;
                DraftText = Pct(d.Fraction) + " · " + DoctrineState.Number(d.Progress) + " DE " + DoctrineState.Number(d.Definition.Hours) + " H · CODIFICACIÓN EN "
                    + DoctrineState.Hours(s.HoursToCodify(d)) + " · " + d.Definition.Measures;
                DraftFill = d.Fraction;
            }
            else
            {
                DraftTitle = "MESA DE REDACCIÓN LIBRE";
                DraftText = !Open
                    ? "LA OFICINA SE CONSTITUYE TRAS DOS JORNADAS DE CAMPAÑA."
                    : ready > 0
                        ? ready + (ready == 1 ? " EXPEDIENTE CON PRUEBAS REUNIDAS" : " EXPEDIENTES CON PRUEBAS REUNIDAS") + ": LA OFICINA PIERDE " + DoctrineState.Number(rate) + " H DE REDACCIÓN CADA HORA."
                        : codified == s.Documents.Count
                            ? "TODA LA DOCTRINA DEL CATÁLOGO ESTÁ CODIFICADA."
                            : "NINGÚN EXPEDIENTE TIENE SUS PRUEBAS: SE REÚNEN EN LA CAMPAÑA.";
                DraftFill = 0;
            }

            CampaignText = "CAMPAÑA " + s.Campaign + " · " + (s.InheritedCount > 0
                ? s.InheritedCount + (s.InheritedCount == 1 ? " EXPEDIENTE CODIFICADO RECIBIDO" : " EXPEDIENTES CODIFICADOS RECIBIDOS") + " DE CAMPAÑAS ANTERIORES"
                : "SIN DOCTRINA HEREDADA");
            LegacyText = "LO CODIFICADO PASA A CADA CAMPAÑA NUEVA CON SUS NORMAS EN VIGOR. EL AVANCE DE REDACCIÓN Y LAS PRUEBAS SON DE LA CAMPAÑA Y SE PIERDEN CON EL REPLIEGUE.";

            BuildBranches(s);

            _inForce.Clear();
            for (int i = 0; i < s.Documents.Count; i++)
            {
                DoctrineDocument doc = s.Documents[i];
                if (doc.Codified) _inForce.Add(doc.Code + " · " + doc.Definition.Measures + " · CAMPAÑA " + doc.CodifiedCampaign);
            }

            if (s.Reports.Count > 0)
            {
                DoctrineReport r = s.Reports[0];
                ReportTitle = "ÚLTIMO PARTE · " + RearPersonnelState.When(r.Minute);
                ReportText = r.Text;
            }
            else
            {
                ReportTitle = "ÚLTIMO PARTE";
                ReportText = Open ? "SIN PARTES TODAVÍA: EL PRIMERO A LAS " + RearPersonnelState.Clock(s.Office.ReportMinute) + "." : "OFICINA SIN CONSTITUIR.";
            }

            _journal.Clear();
            for (int i = 0; i < s.Journal.Count; i++) _journal.Add(RearPersonnelState.When(s.Journal[i].Minute) + " · " + s.Journal[i].Text);
            Totals = "EN ESTA CAMPAÑA: " + s.CampaignCodified + " CODIFICADOS · " + DoctrineState.Number(s.CampaignHours) + " H · +" + DoctrineState.Number(s.CampaignReward) + " EXD · "
                + DoctrineState.Number(s.IdleHours) + " H CON LA MESA LIBRE · EN TOTAL: " + codified + " CODIFICADOS · " + DoctrineState.Number(s.TotalHours) + " H · +"
                + DoctrineState.Number(s.TotalReward) + " EXD";
        }

        private void BuildBranches(DoctrineState s)
        {
            if (_branches.Count != s.Branches.Count) _branches.Clear();
            if (_branches.Count == 0)
            {
                _rows.Clear();
                for (int i = 0; i < s.Branches.Count; i++) _branches.Add(new DoctrineBranchRow { Id = s.Branches[i].Id });
                for (int i = 0; i < s.Documents.Count; i++)
                {
                    DoctrineDocument doc = s.Documents[i];
                    var row = new DoctrineDocumentRow { Id = doc.Id };
                    _rows[doc.Id] = row;
                    for (int k = 0; k < _branches.Count; k++)
                    {
                        if (_branches[k].Id == doc.Definition.Branch) _branches[k].DocumentList.Add(row);
                    }
                }

                for (int k = 0; k < _branches.Count; k++)
                {
                    _branches[k].DocumentList.Sort((a, b) =>
                    {
                        DoctrineDocument da = s.Find(a.Id), db = s.Find(b.Id);
                        return da.Definition.Tier != db.Definition.Tier ? da.Definition.Tier.CompareTo(db.Definition.Tier) : da.Index.CompareTo(db.Index);
                    });
                }
            }

            for (int k = 0; k < _branches.Count; k++)
            {
                DoctrineBranchRow b = _branches[k];
                DoctrineDefinition d = s.Branches[k];
                int done = s.CodifiedCount(d);
                b.Name = d.Name;
                b.Fill = b.DocumentList.Count > 0 ? (double)done / b.DocumentList.Count : 0;
                b.Text = d.Abbr + " · " + d.Name + " · " + done + " DE " + b.DocumentList.Count + " CODIFICADOS";
                for (int i = 0; i < b.DocumentList.Count; i++) DocumentRow(s, s.Find(b.DocumentList[i].Id), b.DocumentList[i]);
            }
        }

        private static void DocumentRow(DoctrineState s, DoctrineDocument doc, DoctrineDocumentRow row)
        {
            DoctrineDefinition d = doc.Definition;
            row.Code = d.Code;
            row.Title = doc.Title;
            row.Tier = d.Tier;
            row.Status = s.StatusOf(doc);
            row.Codified = doc.Codified;
            row.Fill = doc.Fraction;
            row.Measures = d.Measures;
            row.Thesis = d.Thesis;
            var effects = new StringBuilder();
            for (int i = 0; i < d.Effects.Count; i++) effects.Append(i == 0 ? string.Empty : " · ").Append(StatLabels.DescribeEffect(d.Effects[i]));
            row.Effects = effects.ToString();
            row.CostText = DoctrineState.Number(d.Hours) + " H DE REDACCIÓN · +" + DoctrineState.Number(d.Reward) + " EXD AL ARCHIVO";
            if (d.Evidence != null && !doc.Codified)
            {
                // Hasta la cifra pedida: con las pruebas reunidas, el panel no recompone porque el contador siga subiendo.
                double have = s.EvidenceUpTo(doc);
                row.EvidenceFill = s.EvidenceFraction(doc);
                row.EvidenceText = "PRUEBAS: " + DoctrineState.Number(Math.Min(have, d.Evidence.Amount)) + " DE " + DoctrineState.Number(d.Evidence.Amount) + " " + d.Evidence.Label;
            }
            else
            {
                row.EvidenceFill = 1;
                row.EvidenceText = string.Empty;
            }

            string detail;
            DoctrineResult can = s.CanDraft(doc, out detail);
            row.CanDraft = can == DoctrineResult.Ok;
            row.DraftDetail = row.CanDraft ? string.Empty : detail;
            row.DraftLabel = doc.Progress > 1e-9 && !doc.Codified ? "REANUDAR" : "REDACTAR";
            switch (row.Status)
            {
                case DoctrineStatus.Codified:
                    row.StatusText = (doc.Inherited ? "HEREDADO · " : string.Empty) + "CODIFICADO EN LA CAMPAÑA " + doc.CodifiedCampaign
                        + (doc.CodifiedAt >= 0 ? " " + RearPersonnelState.When(doc.CodifiedAt) : string.Empty);
                    break;
                case DoctrineStatus.Drafting:
                    row.StatusText = "EN REDACCIÓN " + Pct(doc.Fraction) + " · CODIFICACIÓN EN " + DoctrineState.Hours(s.HoursToCodify(doc));
                    break;
                case DoctrineStatus.Suspended:
                    row.StatusText = "SUSPENDIDO " + Pct(doc.Fraction);
                    break;
                case DoctrineStatus.Available:
                    row.StatusText = row.CanDraft ? "PRUEBAS REUNIDAS" : "PRUEBAS REUNIDAS · " + detail;
                    break;
                case DoctrineStatus.Gathering:
                    row.StatusText = "FALTAN PRUEBAS";
                    break;
                default:
                    row.StatusText = "REQUIERE " + s.MissingRequirements(doc);
                    break;
            }
        }

        private static string Pct(double fraction) => Math.Floor(fraction * 100 + 1e-9).ToString("0", CultureInfo.InvariantCulture) + " %";

        private static string Percent(double factor) => Math.Round(factor * 100).ToString("0", CultureInfo.InvariantCulture) + " %";

        // ---------------------------------------------------------------- Órdenes

        public static DraftDoctrineCommand Draft(GameManager game, DoctrineDocumentRow row)
        {
            if (game == null || row == null) return null;
            var c = new DraftDoctrineCommand(row.Id);
            game.Enqueue(c);
            return c;
        }

        public static SuspendDoctrineCommand Suspend(GameManager game)
        {
            if (game == null) return null;
            var c = new SuspendDoctrineCommand();
            game.Enqueue(c);
            return c;
        }
    }
}
