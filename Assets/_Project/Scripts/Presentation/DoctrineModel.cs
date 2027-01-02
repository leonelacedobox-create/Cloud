using System;
using System.Collections.Generic;
using Retaguardia.Core;
using Retaguardia.Core.Text;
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
        private readonly TextComposer _text = new TextComposer(256);
        private string _shape, _shapeLast;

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

        /// <summary>Forma del panel para la vista; se guarda hasta que el panel recompone (0.0.92).</summary>
        public string Shape()
        {
            if (_shape != null) return _shape;
            int documents = 0;
            for (int i = 0; i < _branches.Count; i++) documents += _branches[i].DocumentList.Count;
            _text.Begin().Add(Visible ? "True" : "False").Add(':').Add(_branches.Count).Add(':').Add(documents).Add(':').Add(_inForce.Count).Add(':').Add(_journal.Count);
            return _shape = _shapeLast = _text.Text(_shapeLast);
        }

        /// <summary>Veces que el panel ha recompuesto sus textos tras pasar la puerta (0.0.92).</summary>
        public int Compositions { get; private set; }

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
            // Puerta de refresco (0.0.92): la firma común de investigación y doctrina.
            _gate.Begin(game);
            DoctrineSignature.Add(_gate, game.Context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            Compositions++;
            _shape = null;
            Open = s.Open;

            // Cada texto se compone en el búfer y conserva su cadena si dice lo mismo (0.0.92).
            TextComposer t = _text;
            double rate = s.Rate;
            t.Begin().Add(s.Office.Name).Add(": ").Add(s.Officers).Add(s.Officers == 1 ? " OFICIAL" : " OFICIALES").Add(" · ");
            OfficeText = DoctrineState.AddNumber(t, rate).Add(" H DE REDACCIÓN POR HORA").Text(OfficeText);
            DoctrineState.AddNumber(t.Begin().Add("POR OFICIAL "), s.Office.HoursPerOfficer).Add(" H/H · VELOCIDAD DE REDACCIÓN ");
            RateText = AddPercent(t, s.Speed).Add(" · TOPE ").Add(s.Office.MaxOfficers).Add(" OFICIALES").Text(RateText);
            int codified = s.CodifiedCount();
            Fill = s.Documents.Count > 0 ? (double)codified / s.Documents.Count : 0;
            int ready = s.CountOf(DoctrineStatus.Available) + s.CountOf(DoctrineStatus.Suspended);
            SummaryText = t.Begin().Add("CODIFICADOS ").Add(codified).Add(" DE ").Add(s.Documents.Count).Add(" · EN REDACCIÓN ").Add(s.CountOf(DoctrineStatus.Drafting))
                .Add(" · CON PRUEBAS ").Add(ready).Add(" · FALTAN PRUEBAS ").Add(s.CountOf(DoctrineStatus.Gathering)).Add(" · BLOQUEADOS ").Add(s.CountOf(DoctrineStatus.Locked))
                .Text(SummaryText);

            DoctrineDocument d = s.Drafting;
            Idle = Open && d == null && ready > 0;
            CanSuspend = d != null;
            if (d != null)
            {
                DraftTitle = d.AddTitle(t.Begin().Add("EN REDACCIÓN: ")).Text(DraftTitle);
                DoctrineState.AddNumber(AddPct(t.Begin(), d.Fraction).Add(" · "), d.Progress).Add(" DE ");
                DoctrineState.AddHours(DoctrineState.AddNumber(t, d.Definition.Hours).Add(" H · CODIFICACIÓN EN "), s.HoursToCodify(d));
                DraftText = t.Add(" · ").Add(d.Definition.Measures).Text(DraftText);
                DraftFill = d.Fraction;
            }
            else
            {
                DraftTitle = "MESA DE REDACCIÓN LIBRE";
                DraftText = !Open
                    ? "LA OFICINA SE CONSTITUYE TRAS DOS JORNADAS DE CAMPAÑA."
                    : ready > 0
                        ? DoctrineState.AddNumber(t.Begin().Add(ready).Add(ready == 1 ? " EXPEDIENTE CON PRUEBAS REUNIDAS" : " EXPEDIENTES CON PRUEBAS REUNIDAS").Add(": LA OFICINA PIERDE "), rate)
                            .Add(" H DE REDACCIÓN CADA HORA.").Text(DraftText)
                        : codified == s.Documents.Count
                            ? "TODA LA DOCTRINA DEL CATÁLOGO ESTÁ CODIFICADA."
                            : "NINGÚN EXPEDIENTE TIENE SUS PRUEBAS: SE REÚNEN EN LA CAMPAÑA.";
                DraftFill = 0;
            }

            t.Begin().Add("CAMPAÑA ").Add(s.Campaign).Add(" · ");
            if (s.InheritedCount > 0)
            {
                t.Add(s.InheritedCount).Add(s.InheritedCount == 1 ? " EXPEDIENTE CODIFICADO RECIBIDO" : " EXPEDIENTES CODIFICADOS RECIBIDOS").Add(" DE CAMPAÑAS ANTERIORES");
            }
            else
            {
                t.Add("SIN DOCTRINA HEREDADA");
            }

            CampaignText = t.Text(CampaignText);
            LegacyText = "LO CODIFICADO PASA A CADA CAMPAÑA NUEVA CON SUS NORMAS EN VIGOR. EL AVANCE DE REDACCIÓN Y LAS PRUEBAS SON DE LA CAMPAÑA Y SE PIERDEN CON EL REPLIEGUE.";

            BuildBranches(s, t);

            int inForce = 0;
            for (int i = 0; i < s.Documents.Count; i++)
            {
                DoctrineDocument doc = s.Documents[i];
                if (!doc.Codified) continue;
                Set(_inForce, inForce++, t.Begin().Add(doc.Code).Add(" · ").Add(doc.Definition.Measures).Add(" · CAMPAÑA ").Add(doc.CodifiedCampaign));
            }

            Trim(_inForce, inForce);
            if (s.Reports.Count > 0)
            {
                DoctrineReport r = s.Reports[0];
                ReportTitle = RearPersonnelState.AddWhen(t.Begin().Add("ÚLTIMO PARTE · "), r.Minute).Text(ReportTitle);
                ReportText = r.Text;
            }
            else
            {
                ReportTitle = "ÚLTIMO PARTE";
                ReportText = Open
                    ? RearPersonnelState.AddClock(t.Begin().Add("SIN PARTES TODAVÍA: EL PRIMERO A LAS "), s.Office.ReportMinute).Add('.').Text(ReportText)
                    : "OFICINA SIN CONSTITUIR.";
            }

            for (int i = 0; i < s.Journal.Count; i++) Set(_journal, i, RearPersonnelState.AddWhen(t.Begin(), s.Journal[i].Minute).Add(" · ").Add(s.Journal[i].Text));
            Trim(_journal, s.Journal.Count);
            DoctrineState.AddNumber(t.Begin().Add("EN ESTA CAMPAÑA: ").Add(s.CampaignCodified).Add(" CODIFICADOS · "), s.CampaignHours).Add(" H · +");
            DoctrineState.AddNumber(DoctrineState.AddNumber(t, s.CampaignReward).Add(" EXD · "), s.IdleHours).Add(" H CON LA MESA LIBRE · EN TOTAL: ").Add(codified).Add(" CODIFICADOS · ");
            DoctrineState.AddNumber(DoctrineState.AddNumber(t, s.TotalHours).Add(" H · +"), s.TotalReward).Add(" EXD");
            Totals = t.Text(Totals);
        }

        private void BuildBranches(DoctrineState s, TextComposer t)
        {
            if (_branches.Count != s.Branches.Count) _branches.Clear();
            if (_branches.Count == 0) CreateBranches(s);
            for (int k = 0; k < _branches.Count; k++)
            {
                DoctrineBranchRow b = _branches[k];
                DoctrineDefinition d = s.Branches[k];
                int done = s.CodifiedCount(d);
                b.Name = d.Name;
                b.Fill = b.DocumentList.Count > 0 ? (double)done / b.DocumentList.Count : 0;
                b.Text = t.Begin().Add(d.Abbr).Add(" · ").Add(d.Name).Add(" · ").Add(done).Add(" DE ").Add(b.DocumentList.Count).Add(" CODIFICADOS").Text(b.Text);
                for (int i = 0; i < b.DocumentList.Count; i++) DocumentRow(s, s.Find(b.DocumentList[i].Id), b.DocumentList[i], t);
            }
        }

        /// <summary>
        /// Las ramas y sus filas, por escalón. Aparte (0.0.92): la comparación del orden captura el estado, y con ella en
        /// <see cref="BuildBranches"/> cada recomposición creaba su cierre aunque las filas ya estuvieran hechas.
        /// </summary>
        private void CreateBranches(DoctrineState s)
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

        private static void DocumentRow(DoctrineState s, DoctrineDocument doc, DoctrineDocumentRow row, TextComposer t)
        {
            DoctrineDefinition d = doc.Definition;
            row.Code = d.Code;
            row.Title = doc.AddTitle(t.Begin()).Text(row.Title);
            row.Tier = d.Tier;
            row.Status = s.StatusOf(doc);
            row.Codified = doc.Codified;
            row.Fill = doc.Fraction;
            row.Measures = d.Measures;
            row.Thesis = d.Thesis;
            t.Begin();
            for (int i = 0; i < d.Effects.Count; i++) StatLabels.AddDescribeEffect(i == 0 ? t : t.Add(" · "), d.Effects[i]);
            row.Effects = t.Text(row.Effects);
            DoctrineState.AddNumber(DoctrineState.AddNumber(t.Begin(), d.Hours).Add(" H DE REDACCIÓN · +"), d.Reward).Add(" EXD AL ARCHIVO");
            row.CostText = t.Text(row.CostText);
            if (d.Evidence != null && !doc.Codified)
            {
                // Hasta la cifra pedida: con las pruebas reunidas, el panel no recompone porque el contador siga subiendo.
                double have = s.EvidenceUpTo(doc);
                row.EvidenceFill = s.EvidenceFraction(doc);
                DoctrineState.AddNumber(DoctrineState.AddNumber(t.Begin().Add("PRUEBAS: "), Math.Min(have, d.Evidence.Amount)).Add(" DE "), d.Evidence.Amount);
                row.EvidenceText = t.Add(' ').Add(d.Evidence.Label).Text(row.EvidenceText);
            }
            else
            {
                row.EvidenceFill = 1;
                row.EvidenceText = string.Empty;
            }

            DoctrineResult can = s.CanDraft(doc, t.Begin());
            row.CanDraft = can == DoctrineResult.Ok;
            row.DraftDetail = row.CanDraft ? string.Empty : t.Text(row.DraftDetail);
            row.DraftLabel = doc.Progress > 1e-9 && !doc.Codified ? "REANUDAR" : "REDACTAR";
            switch (row.Status)
            {
                case DoctrineStatus.Codified:
                    t.Begin();
                    if (doc.Inherited) t.Add("HEREDADO · ");
                    t.Add("CODIFICADO EN LA CAMPAÑA ").Add(doc.CodifiedCampaign);
                    if (doc.CodifiedAt >= 0) RearPersonnelState.AddWhen(t.Add(' '), doc.CodifiedAt);
                    row.StatusText = t.Text(row.StatusText);
                    break;
                case DoctrineStatus.Drafting:
                    row.StatusText = DoctrineState.AddHours(AddPct(t.Begin().Add("EN REDACCIÓN "), doc.Fraction).Add(" · CODIFICACIÓN EN "), s.HoursToCodify(doc)).Text(row.StatusText);
                    break;
                case DoctrineStatus.Suspended:
                    row.StatusText = AddPct(t.Begin().Add("SUSPENDIDO "), doc.Fraction).Text(row.StatusText);
                    break;
                case DoctrineStatus.Available:
                    row.StatusText = row.CanDraft ? "PRUEBAS REUNIDAS" : t.Begin().Add("PRUEBAS REUNIDAS · ").Add(row.DraftDetail).Text(row.StatusText);
                    break;
                case DoctrineStatus.Gathering:
                    row.StatusText = "FALTAN PRUEBAS";
                    break;
                default:
                    row.StatusText = s.AddMissingRequirements(t.Begin().Add("REQUIERE "), doc).Text(row.StatusText);
                    break;
            }
        }

        private static TextComposer AddPct(TextComposer into, double fraction) => into.Add(Math.Floor(fraction * 100 + 1e-9), "0").Add(" %");

        private static TextComposer AddPercent(TextComposer into, double factor) => into.Add(Math.Round(factor * 100), "0").Add(" %");

        private static void Set(List<string> list, int i, TextComposer t)
        {
            if (i < list.Count) list[i] = t.Text(list[i]);
            else list.Add(t.ToString());
        }

        private static void Trim<T>(List<T> list, int n)
        {
            if (list.Count > n) list.RemoveRange(n, list.Count - n);
        }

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
