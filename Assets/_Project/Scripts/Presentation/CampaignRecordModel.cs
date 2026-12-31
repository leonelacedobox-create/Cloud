using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Data.Definitions;
using Retaguardia.Simulation.Records;

namespace Retaguardia.Presentation
{
    /// <summary>Tarjeta de cabecera del registro de campaña: cifra de la campaña, de la jornada y mejor jornada.</summary>
    public sealed class RecordCard
    {
        internal RecordCard(RecordDefinition definition)
        {
            Definition = definition;
        }

        public RecordDefinition Definition { get; }

        public string Name => Definition.Name;

        public string ValueText { get; internal set; } = string.Empty;

        public string TodayText { get; internal set; } = string.Empty;

        public string NoteText { get; internal set; } = string.Empty;

        public bool Adverse => Definition.Adverse;

        /// <summary>La cifra de la jornada en curso ya supera la mejor jornada cerrada (en las adversas, la peor).</summary>
        public bool Pace { get; internal set; }
    }

    /// <summary>Fila de una cifra en su sección: campaña, jornada, media y marca (o máximo, mínimo, racha).</summary>
    public sealed class RecordRow
    {
        internal RecordRow(RecordDefinition definition)
        {
            Definition = definition;
        }

        public RecordDefinition Definition { get; }

        public string Name => Definition.Name;

        public string Description => Definition.Description;

        public string TotalText { get; internal set; } = string.Empty;

        public string TodayText { get; internal set; } = string.Empty;

        public string AverageText { get; internal set; } = string.Empty;

        public string BestText { get; internal set; } = string.Empty;

        public bool Adverse => Definition.Adverse;

        /// <summary>Marca batida en el último cierre de jornada.</summary>
        public bool Fresh { get; internal set; }

        /// <summary>Su indicador no lo registró ningún módulo: queda en blanco.</summary>
        public bool Blank { get; internal set; }
    }

    /// <summary>Sección del registro (INDUSTRIA, LOGÍSTICA, FRENTE, RETAGUARDIA, MANDO).</summary>
    public sealed class RecordBlock
    {
        internal RecordBlock(TrendGroup group)
        {
            Group = group;
            Label = TrendFormat.GroupLabel(group);
        }

        public TrendGroup Group { get; }

        public string Label { get; }

        public List<RecordRow> Rows { get; } = new List<RecordRow>();
    }

    /// <summary>Fila de una tabla del registro: rótulo y celdas (diario de jornadas, hoja histórica).</summary>
    public sealed class RecordTableRow
    {
        internal RecordTableRow(int cells)
        {
            Cells = new string[cells];
            for (int i = 0; i < cells; i++) Cells[i] = string.Empty;
        }

        public string Label { get; internal set; } = string.Empty;

        public string[] Cells { get; }

        /// <summary>Fila destacada (la jornada en curso, la campaña en curso, el total de todas).</summary>
        public bool Emphasis { get; internal set; }

        /// <summary>Jornada medida en parte.</summary>
        public bool Partial { get; internal set; }
    }

    /// <summary>
    /// Modo REGISTRO DE CAMPAÑA de la pestaña ARCHIVO (0.0.80): cabecera con la campaña, la jornada y el tiempo sostenido;
    /// tarjetas de las cifras de cabecera; secciones con cada cifra (campaña, jornada, media, mejor jornada, máximo, mínimo
    /// o racha); diario de las últimas <see cref="LedgerRows"/> jornadas; hoja histórica de las campañas cerradas con el
    /// repliegue y su total; y el último parte de campaña. Solo lee <see cref="RecordState"/>; recompone sus textos cuando
    /// cambia la revisión del registro, y nada mientras <see cref="Active"/> está apagado.
    /// </summary>
    public sealed class CampaignRecordModel
    {
        /// <summary>Jornadas cerradas que muestra el diario (además de la jornada en curso).</summary>
        public const int LedgerRows = 7;

        private readonly List<RecordCard> _cards = new List<RecordCard>();
        private readonly List<RecordBlock> _blocks = new List<RecordBlock>();
        private readonly List<RecordTableRow> _ledger = new List<RecordTableRow>();
        private readonly List<RecordTableRow> _history = new List<RecordTableRow>();
        private readonly List<string> _ledgerColumns = new List<string>();
        private readonly List<string> _historyColumns = new List<string>();
        private readonly List<RecordDefinition> _historyLines = new List<RecordDefinition>();
        private readonly HashSet<string> _fresh = new HashSet<string>(StringComparer.Ordinal);
        private RecordState _state;
        private GameManager _game;
        private int _revision = -1;

        /// <summary>El modo está a la vista: solo entonces se recompone.</summary>
        public bool Active { get; set; }

        public bool Available { get; private set; }

        /// <summary>Sube con cada recomposición (firma de refresco de la vista).</summary>
        public int Version { get; private set; }

        /// <summary>Cambia cuando cambia la forma (secciones, filas, columnas): la vista reconstruye.</summary>
        public int Shape { get; private set; }

        public string HeaderText { get; private set; } = string.Empty;

        public string StatusText { get; private set; } = string.Empty;

        public IReadOnlyList<RecordCard> Cards => _cards;

        public IReadOnlyList<RecordBlock> Blocks => _blocks;

        public IReadOnlyList<string> LedgerColumns => _ledgerColumns;

        /// <summary>Jornada en curso primero, luego las cerradas de la más reciente a la más antigua y la fila de medias.</summary>
        public IReadOnlyList<RecordTableRow> Ledger => _ledger;

        public IReadOnlyList<string> HistoryColumns => _historyColumns;

        /// <summary>Campaña en curso, campañas cerradas (de la más reciente a la más antigua) y total de todas.</summary>
        public IReadOnlyList<RecordTableRow> History => _history;

        public string LedgerNote { get; private set; } = string.Empty;

        public string HistoryNote { get; private set; } = string.Empty;

        public string ReportTitle { get; private set; } = string.Empty;

        public string ReportText { get; private set; } = string.Empty;

        /// <summary>Cifras en blanco por falta de indicador.</summary>
        public string BlankText { get; private set; } = string.Empty;

        public void Refresh(GameManager game)
        {
            if (!Active) return;
            if (!ReferenceEquals(game, _game))
            {
                _game = game;
                _state = null;
                if (game != null) game.Context.Services.TryGet(out _state);
                _revision = -1;
                Build();
            }

            Available = _state != null;
            if (!Available || _state.Revision == _revision) return;
            _revision = _state.Revision;
            Compose();
            Version++;
        }

        private void Build()
        {
            _cards.Clear();
            _blocks.Clear();
            _ledgerColumns.Clear();
            _historyColumns.Clear();
            _historyLines.Clear();
            _ledger.Clear();
            _history.Clear();
            Shape++;
            if (_state == null) return;
            RecordCatalog catalog = _state.Catalog;
            for (int i = 0; i < catalog.Headlines.Count; i++) _cards.Add(new RecordCard(catalog.Headlines[i]));
            RecordBlock block = null;
            for (int i = 0; i < catalog.All.Count; i++)
            {
                RecordDefinition d = catalog.All[i];
                if (block == null || block.Group != d.Group)
                {
                    block = new RecordBlock(d.Group);
                    _blocks.Add(block);
                }

                block.Rows.Add(new RecordRow(d));
            }

            for (int i = 0; i < catalog.LedgerColumns.Count; i++) _ledgerColumns.Add(catalog.LedgerColumns[i].Abbreviation);
            _historyColumns.Add("JORN.");
            _historyColumns.Add("TIEMPO");
            for (int i = 0; i < catalog.Headlines.Count; i++)
            {
                RecordDefinition d = catalog.Headlines[i];
                if (d.Mode != RecordMode.Total) continue;
                _historyLines.Add(d);
                _historyColumns.Add(d.Abbreviation);
            }
        }

        private void Compose()
        {
            RecordState s = _state;
            _fresh.Clear();
            for (int i = 0; i < s.LastBroken.Count; i++) _fresh.Add(s.LastBroken[i].Definition.Id);
            RecordLine elapsed = null;
            for (int i = 0; i < s.Lines.Count; i++)
                if (s.Lines[i].Definition.Mode == RecordMode.Elapsed) elapsed = s.Lines[i];
            HeaderText = string.Format(CultureInfo.InvariantCulture, "CAMPAÑA {0} · JORNADA D+{1} · {2} SOSTENIDAS · {3} JORNADAS CERRADAS",
                s.Campaign, s.Day, elapsed != null ? RecordState.Hours(elapsed.Value) : "—", s.ClosedDays);
            StatusText = !s.Armed
                ? "REGISTRO SIN ABRIR: SE ABRE CON EL PRIMER CICLO DE LA CAMPAÑA."
                : s.DayPartial
                    ? "LA JORNADA EN CURSO SE MIDE EN PARTE: EL REGISTRO SE ABRIÓ A LAS " + Clock(s.DayOpenMinute) + "."
                    : "JORNADA EN CURSO ABIERTA A LAS " + Clock(s.DayOpenMinute) + ". CIERRE A LAS 00:00 CON PARTE DE CAMPAÑA.";

            for (int i = 0; i < _cards.Count; i++) ComposeCard(_cards[i], s);
            for (int b = 0; b < _blocks.Count; b++)
                for (int r = 0; r < _blocks[b].Rows.Count; r++) ComposeRow(_blocks[b].Rows[r], s);
            ComposeLedger(s);
            ComposeHistory(s, elapsed);
            ReportTitle = s.Reports > 0 ? "ÚLTIMO PARTE DE CAMPAÑA (" + s.Reports.ToString(CultureInfo.InvariantCulture) + " EMITIDOS)" : "PARTE DE CAMPAÑA";
            ReportText = s.LastReport.Length > 0 ? s.LastReport : "SIN PARTES: EL PRIMERO SE EMITE AL CERRAR LA JORNADA, A LAS 00:00.";
            BlankText = s.Unresolved.Count > 0
                ? "SIN INDICADOR EN ESTA PARTIDA (EN BLANCO): " + string.Join(", ", s.Unresolved).ToUpperInvariant() + "."
                : string.Empty;
        }

        private void ComposeCard(RecordCard card, RecordState s)
        {
            RecordLine line = s.Lines[card.Definition.Index];
            RecordDefinition d = card.Definition;
            card.ValueText = RecordState.Text(d, line.Value);
            double today = s.Today(line);
            card.Pace = false;
            if (d.Mode == RecordMode.Elapsed)
            {
                card.TodayText = "JORNADA D+" + s.Day.ToString(CultureInfo.InvariantCulture) + ": " + RecordState.Hours(today);
                card.NoteText = "DESDE EL INICIO DE OPERACIONES, " + Clock(s.StartMinute) + " D+" + (s.StartMinute / 1440).ToString(CultureInfo.InvariantCulture);
                return;
            }

            card.TodayText = "JORNADA: " + RecordState.Text(d, today);
            if (line.HasBest)
            {
                card.NoteText = (d.Adverse ? "PEOR JORNADA: " : "MEJOR JORNADA: ") + RecordState.Text(d, line.Best) + " (D+" + line.BestDay.ToString(CultureInfo.InvariantCulture) + ")";
                card.Pace = !double.IsNaN(today) && today > line.Best + 1e-9;
            }
            else
            {
                card.NoteText = s.ClosedDays > 0 ? (d.Adverse ? "NINGUNA JORNADA CON REGISTRO" : "SIN MARCA TODAVÍA") : "MARCA AL CERRAR LA PRIMERA JORNADA";
            }
        }

        private void ComposeRow(RecordRow row, RecordState s)
        {
            RecordLine line = s.Lines[row.Definition.Index];
            RecordDefinition d = row.Definition;
            row.Fresh = _fresh.Contains(d.Id);
            row.Blank = !line.Resolved && d.Mode != RecordMode.Elapsed;
            if (row.Blank)
            {
                row.TotalText = "S/D";
                row.TodayText = row.AverageText = row.BestText = string.Empty;
                return;
            }

            double today = s.Today(line);
            switch (d.Mode)
            {
                case RecordMode.Total:
                    row.TotalText = RecordState.Text(d, line.Value);
                    row.TodayText = "HOY " + RecordState.Text(d, today);
                    row.AverageText = s.ClosedDays > 0 ? "MEDIA " + RecordState.Text(d, s.Average(line)) : "MEDIA —";
                    row.BestText = line.HasBest
                        ? (d.Adverse ? "PEOR " : "MEJOR ") + RecordState.Text(d, line.Best) + " D+" + line.BestDay.ToString(CultureInfo.InvariantCulture)
                        : (d.Adverse ? "PEOR —" : "MEJOR —");
                    break;
                case RecordMode.Peak:
                case RecordMode.Low:
                    row.TotalText = line.HasExtreme ? RecordState.Text(d, line.Extreme) : "—";
                    row.TodayText = "HOY " + (double.IsNaN(today) ? "—" : RecordState.Text(d, today));
                    row.AverageText = "AHORA " + (line.HasValue ? RecordState.Text(d, line.Value) : "—");
                    row.BestText = line.HasExtreme ? "D+" + (line.ExtremeMinute / 1440).ToString(CultureInfo.InvariantCulture) + " " + Clock(line.ExtremeMinute) : string.Empty;
                    break;
                case RecordMode.Streak:
                    row.TotalText = line.Streak.ToString(CultureInfo.InvariantCulture) + " " + d.Unit;
                    row.TodayText = today > 1e-9 ? "HOY INTERRUMPIDA" : "HOY LIMPIA";
                    row.AverageText = string.Empty;
                    row.BestText = line.LongestStreak > 0
                        ? "MÁS LARGA " + line.LongestStreak.ToString(CultureInfo.InvariantCulture) + " (HASTA D+" + line.LongestEndDay.ToString(CultureInfo.InvariantCulture) + ")"
                        : "MÁS LARGA —";
                    break;
                default:
                    row.TotalText = RecordState.Hours(line.Value);
                    row.TodayText = "HOY " + RecordState.Hours(today);
                    row.AverageText = s.ClosedDays.ToString(CultureInfo.InvariantCulture) + " JORNADAS CERRADAS";
                    row.BestText = string.Empty;
                    break;
            }
        }

        private void ComposeLedger(RecordState s)
        {
            IReadOnlyList<RecordDefinition> columns = s.Catalog.LedgerColumns;
            int rows = Math.Min(LedgerRows, s.Ledger.Count) + 2;
            while (_ledger.Count < rows) _ledger.Add(new RecordTableRow(columns.Count));
            while (_ledger.Count > rows) _ledger.RemoveAt(_ledger.Count - 1);
            RecordTableRow current = _ledger[0];
            current.Label = "D+" + s.Day.ToString(CultureInfo.InvariantCulture) + " EN CURSO";
            current.Emphasis = true;
            current.Partial = s.DayPartial;
            for (int c = 0; c < columns.Count; c++)
            {
                RecordLine line = s.Lines[columns[c].Index];
                current.Cells[c] = RecordState.Number(s.Today(line), columns[c].Decimals);
            }

            int shown = rows - 2;
            for (int i = 0; i < shown; i++)
            {
                RecordDay day = s.Ledger[s.Ledger.Count - 1 - i];
                RecordTableRow row = _ledger[1 + i];
                row.Label = "D+" + day.Day.ToString(CultureInfo.InvariantCulture) + (day.Partial ? " (PARTE)" : string.Empty);
                row.Emphasis = false;
                row.Partial = day.Partial;
                for (int c = 0; c < columns.Count; c++) row.Cells[c] = RecordState.Number(day.Value(columns[c].Index), columns[c].Decimals);
            }

            RecordTableRow mean = _ledger[rows - 1];
            mean.Label = "MEDIA";
            mean.Emphasis = true;
            mean.Partial = false;
            for (int c = 0; c < columns.Count; c++)
                mean.Cells[c] = RecordState.Number(s.Average(s.Lines[columns[c].Index]), columns[c].Decimals);
            LedgerNote = s.Ledger.Count == 0
                ? "SIN JORNADAS CERRADAS. CADA JORNADA SE CIERRA A LAS 00:00."
                : string.Format(CultureInfo.InvariantCulture, "{0} DE {1} JORNADAS CERRADAS A LA VISTA; EL DIARIO GUARDA LAS ÚLTIMAS {2}. MEDIA SOBRE TODAS LAS JORNADAS CERRADAS DE LA CAMPAÑA.",
                    shown, s.ClosedDays, RecordState.LedgerDays);
        }

        private void ComposeHistory(RecordState s, RecordLine elapsed)
        {
            int rows = s.History.Count + 1 + (s.History.Count > 0 ? 1 : 0);
            int cells = _historyColumns.Count;
            while (_history.Count < rows) _history.Add(new RecordTableRow(cells));
            while (_history.Count > rows) _history.RemoveAt(_history.Count - 1);
            RecordTableRow current = _history[0];
            current.Label = "CAMPAÑA " + s.Campaign.ToString(CultureInfo.InvariantCulture) + " (EN CURSO)";
            current.Emphasis = true;
            current.Cells[0] = s.ClosedDays.ToString(CultureInfo.InvariantCulture);
            current.Cells[1] = elapsed != null ? RecordState.Hours(elapsed.Value) : "—";
            for (int k = 0; k < _historyLines.Count; k++)
            {
                RecordDefinition d = _historyLines[k];
                current.Cells[2 + k] = RecordState.Number(s.Lines[d.Index].Value, d.Decimals);
            }

            for (int i = 0; i < s.History.Count; i++)
            {
                RecordCampaign c = s.History[i];
                RecordTableRow row = _history[1 + i];
                row.Label = "CAMPAÑA " + c.Campaign.ToString(CultureInfo.InvariantCulture);
                row.Emphasis = false;
                row.Cells[0] = c.Days.ToString(CultureInfo.InvariantCulture);
                row.Cells[1] = RecordState.Hours(c.Hours);
                for (int k = 0; k < _historyLines.Count; k++)
                {
                    RecordDefinition d = _historyLines[k];
                    row.Cells[2 + k] = RecordState.Number(c.Total(d.Id), d.Decimals);
                }
            }

            if (s.History.Count > 0)
            {
                RecordTableRow total = _history[rows - 1];
                total.Label = "TODAS LAS CAMPAÑAS";
                total.Emphasis = true;
                total.Cells[0] = (s.PastDays + s.ClosedDays).ToString(CultureInfo.InvariantCulture);
                total.Cells[1] = elapsed != null ? RecordState.Hours(s.PastTotal(elapsed.Definition.Id) + elapsed.Value) : "—";
                for (int k = 0; k < _historyLines.Count; k++)
                {
                    RecordDefinition d = _historyLines[k];
                    total.Cells[2 + k] = RecordState.Number(s.PastTotal(d.Id) + s.Lines[d.Index].Value, d.Decimals);
                }
            }

            HistoryNote = s.History.Count == 0
                ? "SIN CAMPAÑAS CERRADAS. CON EL REPLIEGUE ESTRATÉGICO, LOS TOTALES DE LA CAMPAÑA PASAN A ESTA HOJA."
                : string.Format(CultureInfo.InvariantCulture, "{0} CAMPAÑAS CERRADAS EN LA HOJA (GUARDA LAS ÚLTIMAS {1}). LOS TOTALES DE TODAS LAS CAMPAÑAS SIGUEN SUMANDO LAS RETIRADAS DE LA HOJA.",
                    s.History.Count, RecordState.HistoryCampaigns);
        }

        /// <summary>Hora de un minuto de campaña: "06:00".</summary>
        public static string Clock(long minute)
        {
            long m = ((minute % 1440) + 1440) % 1440;
            return (m / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (m % 60).ToString("00", CultureInfo.InvariantCulture);
        }
    }
}
