using System;
using System.Collections.Generic;
using Retaguardia.Core;
using Retaguardia.Core.Text;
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
        private readonly TextComposer _text = new TextComposer(256);
        private string _shape, _shapeLast;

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

        /// <summary>Forma del panel para la vista; se guarda hasta que el panel recompone (0.0.93).</summary>
        public string Shape()
        {
            if (_shape != null) return _shape;
            int files = 0;
            for (int i = 0; i < _branches.Count; i++) files += _branches[i].FileList.Count;
            _text.Begin().Add(Visible ? "True" : "False").Add(':').Add(_branches.Count).Add(':').Add(files).Add(':').Add(_queue.Count).Add(':').Add(_measures.Count).Add(':')
                .Add(_journal.Count);
            return _shape = _shapeLast = _text.Text(_shapeLast);
        }

        /// <summary>Veces que el panel ha recompuesto sus textos tras pasar la puerta (0.0.93).</summary>
        public int Compositions { get; private set; }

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
            // Puerta de refresco (0.0.93): la firma común de investigación y doctrina.
            _gate.Begin(game);
            DoctrineSignature.Add(_gate, game.Context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            Compositions++;
            _shape = null;

            // Cada texto se compone en el búfer y conserva su cadena si dice lo mismo (0.0.93).
            TextComposer t = _text;
            double rate = s.Rate;
            t.Begin().Add(s.Office.Name).Add(": ").Add(s.Analysts).Add(s.Analysts == 1 ? " ANALISTA" : " ANALISTAS").Add(" · ");
            OfficeText = ResearchState.AddNumber(t, rate).Add(" H DE ESTUDIO POR HORA").Text(OfficeText);
            ResearchState.AddNumber(t.Begin().Add("POR ANALISTA "), s.Office.HoursPerAnalyst).Add(" H/H · VELOCIDAD DE ESTUDIO ");
            AddPercent(t, s.Speed).Add(" · MORAL DE LA RETAGUARDIA ×").Add(s.Learning, "0.##");
            UpgradeState upgrades;
            UpgradeDefinition room;
            if (game.Context.Services.TryGet(out upgrades) && upgrades.Definitions.TryGet(RoomUpgrade, out room))
            {
                t.Add(" · ").Add(room.Name).Add(' ').Add(upgrades.GetLevel(RoomUpgrade)).Add('/').Add(room.MaxLevel);
            }

            RateText = t.Add(" · TOPE ").Add(s.Office.MaxAnalysts).Add(" ANALISTAS").Text(RateText);

            int closed = s.TotalClosed;
            Fill = s.Files.Count > 0 ? (double)s.ClosedCount() / s.Files.Count : 0;
            SummaryText = t.Begin().Add("CERRADOS ").Add(s.ClosedCount()).Add(" DE ").Add(s.Files.Count).Add(" · EN ESTUDIO ").Add(s.CountOf(ResearchStatus.Studying))
                .Add(" · EN COLA ").Add(s.CountOf(ResearchStatus.Queued)).Add(" · DISPONIBLES ").Add(s.CountOf(ResearchStatus.Available)).Add(" · FALTAN PRUEBAS ")
                .Add(s.CountOf(ResearchStatus.Gathering)).Add(" · BLOQUEADOS ").Add(s.CountOf(ResearchStatus.Locked)).Text(SummaryText);

            ResearchFile study = s.Studying;
            int available = s.CountOf(ResearchStatus.Available);
            Idle = study == null && available > 0;
            if (study != null)
            {
                StudyTitle = t.Begin().Add("EN ESTUDIO: ").Add(study.Title).Text(StudyTitle);
                ResearchState.AddNumber(ResearchState.AddNumber(AddPct(t.Begin(), study.Fraction).Add(" · "), study.Progress).Add(" DE "), study.Definition.Hours).Add(" H · CIERRE EN ");
                StudyText = ResearchState.AddHours(t, s.HoursToClose(study)).Add(" · ").Add(study.Definition.Measures).Text(StudyText);
                StudyFill = study.Fraction;
            }
            else
            {
                StudyTitle = "SIN EXPEDIENTE EN ESTUDIO";
                if (available > 0)
                {
                    t.Begin().Add(available).Add(available == 1 ? " EXPEDIENTE DISPONIBLE" : " EXPEDIENTES DISPONIBLES").Add(": LA SECCIÓN PIERDE ");
                    StudyText = ResearchState.AddNumber(t, rate).Add(" H DE ESTUDIO CADA HORA.").Text(StudyText);
                }
                else
                {
                    StudyText = "NINGÚN EXPEDIENTE DISPONIBLE: SE REÚNEN PRUEBAS EN LA CAMPAÑA.";
                }

                StudyFill = 0;
            }

            QueueText = t.Begin().Add("COLA DE ESTUDIO ").Add(s.Queue.Count).Add(" DE ").Add(s.QueueCapacity).Text(QueueText);

            // Las filas de la cola se reutilizan por su puesto (la vista las lee por índice en cada refresco).
            for (int i = 0; i < s.Queue.Count; i++)
            {
                ResearchFile f = s.Queue[i];
                ResearchQueueRow row;
                if (i < _queue.Count)
                {
                    row = _queue[i];
                }
                else
                {
                    row = new ResearchQueueRow();
                    _queue.Add(row);
                }

                row.Id = f.Id;
                row.Title = f.Title;
                row.Studying = i == 0;
                row.Fill = f.Fraction;
                row.CanPrioritize = i > 0;
                t.Begin();
                if (i == 0) t.Add("EN ESTUDIO");
                else t.Add("PUESTO ").Add(i + 1);
                ResearchState.AddNumber(ResearchState.AddNumber(t.Add(" · "), f.Progress).Add(" DE "), f.Definition.Hours).Add(" H · CIERRE EN ");
                row.Text = ResearchState.AddHours(t, s.HoursToClose(f)).Text(row.Text);
                row.CancelLabel = AddPct(t.Begin().Add("ANULAR (DEVUELVE "), f.Progress > 1e-9 ? s.Office.Refund : 1).Add(')').Text(row.CancelLabel);
            }

            Trim(_queue, s.Queue.Count);
            BuildBranches(s, t);

            int measures = 0;
            for (int i = 0; i < s.Files.Count; i++)
            {
                ResearchFile f = s.Files[i];
                if (f.Closed) Set(_measures, measures++, t.Begin().Add(f.Code).Add(" · ").Add(f.Definition.Measures));
            }

            Trim(_measures, measures);
            if (s.Reports.Count > 0)
            {
                ResearchReport r = s.Reports[0];
                ReportTitle = RearPersonnelState.AddWhen(t.Begin().Add("ÚLTIMO PARTE · "), r.Minute).Text(ReportTitle);
                ReportText = r.Text;
            }
            else
            {
                ReportTitle = "ÚLTIMO PARTE";
                ReportText = RearPersonnelState.AddClock(t.Begin().Add("SIN PARTES TODAVÍA: EL PRIMERO A LAS "), s.Office.ReportMinute).Add('.').Text(ReportText);
            }

            for (int i = 0; i < s.Journal.Count; i++) Set(_journal, i, RearPersonnelState.AddWhen(t.Begin(), s.Journal[i].Minute).Add(" · ").Add(s.Journal[i].Text));
            Trim(_journal, s.Journal.Count);
            t.Begin().Add("ABIERTOS ").Add(s.TotalOpened).Add(" · CERRADOS ").Add(closed).Add(" · ANULADOS ").Add(s.TotalCancelled).Add(" · ");
            ResearchState.AddNumber(ResearchState.AddNumber(t, s.TotalStudied).Add(" H DE ESTUDIO · "), s.IdleHours);
            Totals = t.Add(" H SIN EXPEDIENTE").Text(Totals);
        }

        /// <summary>Mejora que añade analistas a la sección.</summary>
        public const string RoomUpgrade = "upg.research.room";

        /// <summary>
        /// Crea las filas de las ramas y de sus expedientes, por escalón. Va aparte desde la 0.0.93: la comparación del
        /// orden captura el estado, y su cierre se crea al entrar en el método que la contiene, no solo al ordenar.
        /// </summary>
        private void CreateBranches(ResearchState s)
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

        private void BuildBranches(ResearchState s, TextComposer t)
        {
            if (_branches.Count != s.Branches.Count) _branches.Clear();
            if (_branches.Count == 0) CreateBranches(s);
            for (int k = 0; k < _branches.Count; k++)
            {
                ResearchBranchRow b = _branches[k];
                ResearchDefinition d = s.Branches[k];
                int done = s.ClosedCount(d);
                b.Name = d.Name;
                b.Abbr = d.Abbr;
                b.Description = d.Description;
                b.Fill = b.FileList.Count > 0 ? (double)done / b.FileList.Count : 0;
                b.Text = t.Begin().Add(d.Abbr).Add(" · ").Add(d.Name).Add(" · ").Add(done).Add(" DE ").Add(b.FileList.Count).Add(" CERRADOS").Text(b.Text);
                for (int i = 0; i < b.FileList.Count; i++) FileRow(s, s.Find(b.FileList[i].Id), b.FileList[i], t);
            }
        }

        private static void FileRow(ResearchState s, ResearchFile f, ResearchFileRow row, TextComposer t)
        {
            ResearchDefinition d = f.Definition;
            row.Code = d.Code;
            row.Title = f.Title;
            row.Tier = d.Tier;
            row.Status = s.StatusOf(f);
            row.Fill = f.Fraction;
            row.Measures = d.Measures;
            row.Description = d.Description;
            t.Begin();
            for (int i = 0; i < d.Effects.Count; i++) StatLabels.AddDescribeEffect(i == 0 ? t : t.Add(" · "), d.Effects[i]);
            row.Effects = t.Text(row.Effects);
            row.Findings = f.Closed ? d.Findings : string.Empty;
            ResearchState.AddNumber(t.Begin(), d.Hours).Add(" H DE ESTUDIO · ");
            if (d.Cost.IsEmpty) t.Add("SIN MATERIAL");
            else d.Cost.AddDescribe(t.Add("MATERIAL "), s.Economy.Catalog);
            row.CostText = t.Text(row.CostText);
            if (d.Evidence != null)
            {
                // Hasta la cifra pedida: con las pruebas reunidas, el panel no recompone porque el contador siga subiendo.
                double have = s.EvidenceUpTo(f);
                row.EvidenceFill = Math.Max(0, Math.Min(1, have / Math.Max(1e-9, d.Evidence.Amount)));
                ResearchState.AddNumber(ResearchState.AddNumber(t.Begin().Add("PRUEBAS: "), Math.Min(have, d.Evidence.Amount)).Add(" DE "), d.Evidence.Amount);
                row.EvidenceText = t.Add(' ').Add(d.Evidence.Label).Text(row.EvidenceText);
            }
            else
            {
                row.EvidenceFill = 1;
                row.EvidenceText = string.Empty;
            }

            ResearchResult can = s.CanOpen(f, t.Begin());
            row.CanOpen = can == ResearchResult.Ok;
            row.OpenDetail = row.CanOpen ? string.Empty : t.Text(row.OpenDetail);
            switch (row.Status)
            {
                case ResearchStatus.Closed:
                    row.StatusText = RearPersonnelState.AddWhen(t.Begin().Add("CERRADO "), f.ClosedAt).Text(row.StatusText);
                    break;
                case ResearchStatus.Studying:
                    row.StatusText = ResearchState.AddHours(AddPct(t.Begin().Add("EN ESTUDIO "), f.Fraction).Add(" · CIERRE EN "), s.HoursToClose(f)).Text(row.StatusText);
                    break;
                case ResearchStatus.Queued:
                    row.StatusText = ResearchState.AddHours(AddPct(t.Begin().Add("EN COLA "), f.Fraction).Add(" · CIERRE EN "), s.HoursToClose(f)).Text(row.StatusText);
                    break;
                case ResearchStatus.Available:
                    row.StatusText = can == ResearchResult.Ok ? "DISPONIBLE" : t.Begin().Add("DISPONIBLE · ").Add(row.OpenDetail).Text(row.StatusText);
                    break;
                case ResearchStatus.Gathering:
                    row.StatusText = "FALTAN PRUEBAS";
                    break;
                default:
                    row.StatusText = s.AddMissingRequirements(t.Begin().Add("REQUIERE "), f).Text(row.StatusText);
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
