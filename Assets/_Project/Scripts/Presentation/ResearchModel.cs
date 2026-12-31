using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy.Personnel;
using Retaguardia.Progression.Research;
using Retaguardia.Progression.Upgrades;

namespace Retaguardia.Presentation
{
    /// <summary>Un expediente en la pestaña INVESTIGACIÓN (0.0.59).</summary>
    public sealed class ResearchFileRow
    {
        public string Id { get; internal set; } = string.Empty;

        public string Code { get; internal set; } = string.Empty;

        /// <summary>"INF-01 PATRONES DE ACTIVIDAD NOCTURNA".</summary>
        public string Title { get; internal set; } = string.Empty;

        public int Tier { get; internal set; }

        public ResearchStatus Status { get; internal set; }

        /// <summary>"CERRADO D+3 14:00" · "EN ESTUDIO 62 %" · "EN COLA, PUESTO 2" · "DISPONIBLE" · "FALTAN PRUEBAS" · "REQUIERE INF-01".</summary>
        public string StatusText { get; internal set; } = string.Empty;

        /// <summary>"30 H DE ESTUDIO · MATERIAL 2 RPU".</summary>
        public string CostText { get; internal set; } = string.Empty;

        /// <summary>"PRUEBAS: 43 DE 60 CONTACTOS EN EL PERÍMETRO" (vacío sin pruebas).</summary>
        public string EvidenceText { get; internal set; } = string.Empty;

        /// <summary>Pruebas reunidas (0–1); 1 sin pruebas.</summary>
        public double EvidenceFill { get; internal set; } = 1;

        /// <summary>Avance del estudio (0–1).</summary>
        public double Fill { get; internal set; }

        /// <summary>Medidas en texto de parte: "VIGILANCIA +6 %".</summary>
        public string Measures { get; internal set; } = string.Empty;

        /// <summary>Medidas con el nombre de cada estadística: "VIGILANCIA +6%".</summary>
        public string Effects { get; internal set; } = string.Empty;

        /// <summary>Conclusiones (solo cerrado).</summary>
        public string Findings { get; internal set; } = string.Empty;

        public string Description { get; internal set; } = string.Empty;

        public bool CanOpen { get; internal set; }

        /// <summary>Por qué no se puede abrir (vacío si se puede).</summary>
        public string OpenDetail { get; internal set; } = string.Empty;
    }

    /// <summary>Una rama de estudio y sus expedientes, por escalón.</summary>
    public sealed class ResearchBranchRow
    {
        internal readonly List<ResearchFileRow> FileList = new List<ResearchFileRow>();

        public string Id { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        public string Abbr { get; internal set; } = string.Empty;

        /// <summary>"INF · ESTUDIO DEL INFECTADO · 1 DE 4 CERRADOS".</summary>
        public string Text { get; internal set; } = string.Empty;

        public string Description { get; internal set; } = string.Empty;

        public double Fill { get; internal set; }

        public IReadOnlyList<ResearchFileRow> Files => FileList;
    }

    /// <summary>Un expediente de la cola de estudio.</summary>
    public sealed class ResearchQueueRow
    {
        public string Id { get; internal set; } = string.Empty;

        public string Title { get; internal set; } = string.Empty;

        /// <summary>"EN ESTUDIO · 18.6 DE 30 H · CIERRE EN 5.7 H" o "PUESTO 2 · 0 DE 60 H · CIERRE EN 41 H".</summary>
        public string Text { get; internal set; } = string.Empty;

        public double Fill { get; internal set; }

        public bool Studying { get; internal set; }

        public bool CanPrioritize { get; internal set; }

        /// <summary>"ANULAR (DEVUELVE 100 %)" / "ANULAR (DEVUELVE 50 %)".</summary>
        public string CancelLabel { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// Pestaña INVESTIGACIÓN (0.0.59): Sección Técnica de Investigación con analistas, ritmo de estudio y sus
    /// factores; expediente en estudio y cola con PRIORIZAR y ANULAR; ramas con sus expedientes por escalón
    /// (situación, horas, material, pruebas, medidas, conclusiones y ABRIR); medidas en vigor; último parte,
    /// diario y totales. Solo lee <see cref="ResearchState"/>; las órdenes se encolan con los métodos estáticos.
    /// </summary>
    public sealed class ResearchModel
    {
        private readonly List<ResearchBranchRow> _branches = new List<ResearchBranchRow>();
        private readonly List<ResearchQueueRow> _queue = new List<ResearchQueueRow>();
        private readonly List<string> _measures = new List<string>();
        private readonly List<string> _journal = new List<string>();
        private readonly Dictionary<string, ResearchFileRow> _rows = new Dictionary<string, ResearchFileRow>(StringComparer.Ordinal);
        private readonly RefreshGate _gate = new RefreshGate();
        private string _shape;

        public bool Visible { get; private set; }

        /// <summary>"SECCIÓN TÉCNICA DE INVESTIGACIÓN: 2 ANALISTAS · 2 H DE ESTUDIO POR HORA".</summary>
        public string OfficeText { get; private set; } = string.Empty;

        /// <summary>"POR ANALISTA 1 H/H · VELOCIDAD DE ESTUDIO 100 % · MORAL DE LA RETAGUARDIA ×1 · SALA DE ANÁLISIS 0/4".</summary>
        public string RateText { get; private set; } = string.Empty;

        /// <summary>"CERRADOS 3 DE 16 · EN ESTUDIO 1 · EN COLA 2 · DISPONIBLES 2 · FALTAN PRUEBAS 4 · BLOQUEADOS 4".</summary>
        public string SummaryText { get; private set; } = string.Empty;

        /// <summary>Expedientes cerrados (0–1).</summary>
        public double Fill { get; private set; }

        /// <summary>"EN ESTUDIO: INF-01 PATRONES DE ACTIVIDAD NOCTURNA" o "SIN EXPEDIENTE EN ESTUDIO".</summary>
        public string StudyTitle { get; private set; } = string.Empty;

        /// <summary>"62 % · 18.6 DE 30 H · CIERRE EN 5.7 H · VIGILANCIA +6 %".</summary>
        public string StudyText { get; private set; } = string.Empty;

        public double StudyFill { get; private set; }

        /// <summary>Hay expedientes disponibles y la sección no tiene ninguno en estudio.</summary>
        public bool Idle { get; private set; }

        /// <summary>"COLA DE ESTUDIO 2 DE 5".</summary>
        public string QueueText { get; private set; } = string.Empty;

        public string ReportTitle { get; private set; } = string.Empty;

        public string ReportText { get; private set; } = string.Empty;

        /// <summary>"ABIERTOS 4 · CERRADOS 3 · ANULADOS 0 · 112 H DE ESTUDIO · 6 H SIN EXPEDIENTE".</summary>
        public string Totals { get; private set; } = string.Empty;

        public IReadOnlyList<ResearchBranchRow> Branches => _branches;

        public IReadOnlyList<ResearchQueueRow> Queue => _queue;

        /// <summary>Medidas en vigor de los expedientes cerrados: "INF-01 · VIGILANCIA +6 %".</summary>
        public IReadOnlyList<string> Measures => _measures;

        public IReadOnlyList<string> Journal => _journal;

        public ResearchFileRow Find(string id)
        {
            ResearchFileRow r;
            return id != null && _rows.TryGetValue(id, out r) ? r : null;
        }

        /// <summary>Forma del panel para la vista; se guarda hasta que el panel recompone (0.0.89).</summary>
        public string Shape()
        {
            if (_shape != null) return _shape;
            int files = 0;
            for (int i = 0; i < _branches.Count; i++) files += _branches[i].FileList.Count;
            return _shape = Visible + ":" + _branches.Count + ":" + files + ":" + _queue.Count + ":" + _measures.Count + ":" + _journal.Count;
        }

        public void Refresh(GameManager game)
        {
            ResearchState s;
            if (game == null || !game.Context.Services.TryGet(out s) || !s.Configured)
            {
                if (Visible) _shape = null;
                Visible = false;
                _branches.Clear();
                _queue.Clear();
                _measures.Clear();
                _journal.Clear();
                _rows.Clear();
                _gate.Reset();
                return;
            }

            Visible = true;
            // Puerta de refresco (0.0.89): la firma común de investigación y doctrina.
            _gate.Begin(game);
            DoctrineSignature.Add(_gate, game.Context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            _shape = null;
            double rate = s.Rate;
            OfficeText = s.Office.Name + ": " + s.Analysts + (s.Analysts == 1 ? " ANALISTA" : " ANALISTAS") + " · " + ResearchState.Number(rate) + " H DE ESTUDIO POR HORA";
            var sb = new StringBuilder(160);
            sb.Append("POR ANALISTA ").Append(ResearchState.Number(s.Office.HoursPerAnalyst)).Append(" H/H · VELOCIDAD DE ESTUDIO ").Append(Percent(s.Speed))
                .Append(" · MORAL DE LA RETAGUARDIA ×").Append(s.Learning.ToString("0.##", CultureInfo.InvariantCulture));
            UpgradeState upgrades;
            UpgradeDefinition room;
            if (game.Context.Services.TryGet(out upgrades) && upgrades.Definitions.TryGet(RoomUpgrade, out room))
            {
                sb.Append(" · ").Append(room.Name).Append(' ').Append(upgrades.GetLevel(RoomUpgrade)).Append('/').Append(room.MaxLevel);
            }

            sb.Append(" · TOPE ").Append(s.Office.MaxAnalysts).Append(" ANALISTAS");
            RateText = sb.ToString();

            int closed = s.TotalClosed;
            Fill = s.Files.Count > 0 ? (double)s.ClosedCount() / s.Files.Count : 0;
            SummaryText = "CERRADOS " + s.ClosedCount() + " DE " + s.Files.Count + " · EN ESTUDIO " + s.CountOf(ResearchStatus.Studying) + " · EN COLA " + s.CountOf(ResearchStatus.Queued)
                + " · DISPONIBLES " + s.CountOf(ResearchStatus.Available) + " · FALTAN PRUEBAS " + s.CountOf(ResearchStatus.Gathering) + " · BLOQUEADOS " + s.CountOf(ResearchStatus.Locked);

            ResearchFile study = s.Studying;
            int available = s.CountOf(ResearchStatus.Available);
            Idle = study == null && available > 0;
            if (study != null)
            {
                StudyTitle = "EN ESTUDIO: " + study.Title;
                StudyText = Pct(study.Fraction) + " · " + ResearchState.Number(study.Progress) + " DE " + ResearchState.Number(study.Definition.Hours) + " H · CIERRE EN "
                    + ResearchState.Hours(s.HoursToClose(study)) + " · " + study.Definition.Measures;
                StudyFill = study.Fraction;
            }
            else
            {
                StudyTitle = "SIN EXPEDIENTE EN ESTUDIO";
                StudyText = available > 0
                    ? available + (available == 1 ? " EXPEDIENTE DISPONIBLE" : " EXPEDIENTES DISPONIBLES") + ": LA SECCIÓN PIERDE " + ResearchState.Number(rate) + " H DE ESTUDIO CADA HORA."
                    : "NINGÚN EXPEDIENTE DISPONIBLE: SE REÚNEN PRUEBAS EN LA CAMPAÑA.";
                StudyFill = 0;
            }

            QueueText = "COLA DE ESTUDIO " + s.Queue.Count + " DE " + s.QueueCapacity;
            _queue.Clear();
            for (int i = 0; i < s.Queue.Count; i++)
            {
                ResearchFile f = s.Queue[i];
                double eta = s.HoursToClose(f);
                _queue.Add(new ResearchQueueRow
                {
                    Id = f.Id,
                    Title = f.Title,
                    Studying = i == 0,
                    Fill = f.Fraction,
                    CanPrioritize = i > 0,
                    Text = (i == 0 ? "EN ESTUDIO" : "PUESTO " + (i + 1)) + " · " + ResearchState.Number(f.Progress) + " DE " + ResearchState.Number(f.Definition.Hours) + " H · CIERRE EN " + ResearchState.Hours(eta),
                    CancelLabel = "ANULAR (DEVUELVE " + Pct(f.Progress > 1e-9 ? s.Office.Refund : 1) + ")",
                });
            }

            BuildBranches(s);

            _measures.Clear();
            for (int i = 0; i < s.Files.Count; i++)
            {
                ResearchFile f = s.Files[i];
                if (f.Closed) _measures.Add(f.Code + " · " + f.Definition.Measures);
            }

            if (s.Reports.Count > 0)
            {
                ResearchReport r = s.Reports[0];
                ReportTitle = "ÚLTIMO PARTE · " + RearPersonnelState.When(r.Minute);
                ReportText = r.Text;
            }
            else
            {
                ReportTitle = "ÚLTIMO PARTE";
                ReportText = "SIN PARTES TODAVÍA: EL PRIMERO A LAS " + RearPersonnelState.Clock(s.Office.ReportMinute) + ".";
            }

            _journal.Clear();
            for (int i = 0; i < s.Journal.Count; i++) _journal.Add(RearPersonnelState.When(s.Journal[i].Minute) + " · " + s.Journal[i].Text);
            Totals = "ABIERTOS " + s.TotalOpened + " · CERRADOS " + closed + " · ANULADOS " + s.TotalCancelled + " · " + ResearchState.Number(s.TotalStudied) + " H DE ESTUDIO · "
                + ResearchState.Number(s.IdleHours) + " H SIN EXPEDIENTE";
        }

        /// <summary>Mejora que añade analistas a la sección.</summary>
        public const string RoomUpgrade = "upg.research.room";

        private void BuildBranches(ResearchState s)
        {
            if (_branches.Count != s.Branches.Count) _branches.Clear();
            if (_branches.Count == 0)
            {
                _rows.Clear();
                for (int i = 0; i < s.Branches.Count; i++) _branches.Add(new ResearchBranchRow { Id = s.Branches[i].Id });
                for (int i = 0; i < s.Files.Count; i++)
                {
                    ResearchFile f = s.Files[i];
                    var row = new ResearchFileRow { Id = f.Id };
                    _rows[f.Id] = row;
                    for (int k = 0; k < _branches.Count; k++)
                    {
                        if (_branches[k].Id == f.Definition.Branch) _branches[k].FileList.Add(row);
                    }
                }

                for (int k = 0; k < _branches.Count; k++)
                {
                    _branches[k].FileList.Sort((a, b) =>
                    {
                        ResearchFile fa = s.Find(a.Id), fb = s.Find(b.Id);
                        return fa.Definition.Tier != fb.Definition.Tier ? fa.Definition.Tier.CompareTo(fb.Definition.Tier) : fa.Index.CompareTo(fb.Index);
                    });
                }
            }

            for (int k = 0; k < _branches.Count; k++)
            {
                ResearchBranchRow b = _branches[k];
                ResearchDefinition d = s.Branches[k];
                int done = s.ClosedCount(d);
                b.Name = d.Name;
                b.Abbr = d.Abbr;
                b.Description = d.Description;
                b.Fill = b.FileList.Count > 0 ? (double)done / b.FileList.Count : 0;
                b.Text = d.Abbr + " · " + d.Name + " · " + done + " DE " + b.FileList.Count + " CERRADOS";
                for (int i = 0; i < b.FileList.Count; i++) FileRow(s, s.Find(b.FileList[i].Id), b.FileList[i]);
            }
        }

        private static void FileRow(ResearchState s, ResearchFile f, ResearchFileRow row)
        {
            ResearchDefinition d = f.Definition;
            row.Code = d.Code;
            row.Title = f.Title;
            row.Tier = d.Tier;
            row.Status = s.StatusOf(f);
            row.Fill = f.Fraction;
            row.Measures = d.Measures;
            row.Description = d.Description;
            var effects = new StringBuilder();
            for (int i = 0; i < d.Effects.Count; i++) effects.Append(i == 0 ? string.Empty : " · ").Append(StatLabels.DescribeEffect(d.Effects[i]));
            row.Effects = effects.ToString();
            row.Findings = f.Closed ? d.Findings : string.Empty;
            row.CostText = ResearchState.Number(d.Hours) + " H DE ESTUDIO · " + (d.Cost.IsEmpty ? "SIN MATERIAL" : "MATERIAL " + d.Cost.Describe(s.Economy.Catalog));
            if (d.Evidence != null)
            {
                // Hasta la cifra pedida: con las pruebas reunidas, el panel no recompone porque el contador siga subiendo.
                double have = s.EvidenceUpTo(f);
                row.EvidenceFill = Math.Max(0, Math.Min(1, have / Math.Max(1e-9, d.Evidence.Amount)));
                row.EvidenceText = "PRUEBAS: " + ResearchState.Number(Math.Min(have, d.Evidence.Amount)) + " DE " + ResearchState.Number(d.Evidence.Amount) + " " + d.Evidence.Label;
            }
            else
            {
                row.EvidenceFill = 1;
                row.EvidenceText = string.Empty;
            }

            string detail;
            ResearchResult can = s.CanOpen(f, out detail);
            row.CanOpen = can == ResearchResult.Ok;
            row.OpenDetail = row.CanOpen ? string.Empty : detail;
            switch (row.Status)
            {
                case ResearchStatus.Closed:
                    row.StatusText = "CERRADO " + RearPersonnelState.When(f.ClosedAt);
                    break;
                case ResearchStatus.Studying:
                    row.StatusText = "EN ESTUDIO " + Pct(f.Fraction) + " · CIERRE EN " + ResearchState.Hours(s.HoursToClose(f));
                    break;
                case ResearchStatus.Queued:
                    row.StatusText = "EN COLA " + Pct(f.Fraction) + " · CIERRE EN " + ResearchState.Hours(s.HoursToClose(f));
                    break;
                case ResearchStatus.Available:
                    row.StatusText = can == ResearchResult.Ok ? "DISPONIBLE" : "DISPONIBLE · " + detail;
                    break;
                case ResearchStatus.Gathering:
                    row.StatusText = "FALTAN PRUEBAS";
                    break;
                default:
                    row.StatusText = "REQUIERE " + s.MissingRequirements(f);
                    break;
            }
        }

        private static string Pct(double fraction) => Math.Floor(fraction * 100 + 1e-9).ToString("0", CultureInfo.InvariantCulture) + " %";

        private static string Percent(double factor) => Math.Round(factor * 100).ToString("0", CultureInfo.InvariantCulture) + " %";

        // ---------------------------------------------------------------- Órdenes

        public static OpenResearchCommand Open(GameManager game, ResearchFileRow row)
        {
            if (game == null || row == null) return null;
            var c = new OpenResearchCommand(row.Id);
            game.Enqueue(c);
            return c;
        }

        public static CancelResearchCommand Cancel(GameManager game, ResearchQueueRow row)
        {
            if (game == null || row == null) return null;
            var c = new CancelResearchCommand(row.Id);
            game.Enqueue(c);
            return c;
        }

        public static PrioritizeResearchCommand Prioritize(GameManager game, ResearchQueueRow row)
        {
            if (game == null || row == null) return null;
            var c = new PrioritizeResearchCommand(row.Id);
            game.Enqueue(c);
            return c;
        }
    }
}
