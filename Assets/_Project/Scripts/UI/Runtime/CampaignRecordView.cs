using System.Collections.Generic;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Modo REGISTRO DE CAMPAÑA de la pestaña ARCHIVO (0.0.80): cabecera y tarjetas de las cifras principales, secciones
    /// con cada cifra en la columna izquierda; diario de jornadas, hoja histórica de campañas y último parte de campaña en
    /// la derecha. Solo lee <see cref="CampaignRecordModel"/>; reconstruye al cambiar la forma y rebinda textos al cambiar
    /// la versión.
    /// </summary>
    internal sealed class CampaignRecordView
    {
        private readonly CampaignRecordModel _model;
        private readonly HintLine _hints;
        private readonly Label _header;
        private readonly Label _status;
        private readonly Label _blank;
        private readonly VisualElement _cardHost;
        private readonly List<CardView> _cards = new List<CardView>();
        private readonly VisualElement _blockHost;
        private readonly List<RowView> _rows = new List<RowView>();
        private readonly TableView _ledger;
        private readonly Label _ledgerNote;
        private readonly TableView _history;
        private readonly Label _historyNote;
        private readonly Label _reportTitle;
        private readonly Label _reportText;
        private int _shape = -1;
        private int _version = -1;

        public CampaignRecordView(CampaignRecordModel model, HintLine hints)
        {
            _model = model;
            _hints = hints;
            Root = Ui.Box("page-columns", "record");

            ScrollView left = Ui.Scroll("column", "record__column");
            Root.Add(left);
            ScrollView right = Ui.Scroll("column", "record__column");
            Root.Add(right);

            VisualElement body;
            left.contentContainer.Add(Ui.Panel("REGISTRO DE CAMPAÑA", out body, "front__panel"));
            _header = Ui.Text(string.Empty, "front__title");
            body.Add(_header);
            _status = Ui.Text(string.Empty, "front__note");
            body.Add(_status);
            _cardHost = Ui.Box("record__cards");
            body.Add(_cardHost);
            _blank = Ui.Text(string.Empty, "front__note", "record__blank");
            body.Add(_blank);
            _blockHost = Ui.Box("record__blocks");
            left.contentContainer.Add(_blockHost);

            VisualElement side = right.contentContainer;
            side.Add(Ui.Panel("DIARIO DE JORNADAS", out body, "front__panel"));
            _ledger = new TableView();
            body.Add(_ledger.Root);
            _ledgerNote = Ui.Text(string.Empty, "front__note");
            body.Add(_ledgerNote);
            side.Add(Ui.Panel("HOJA HISTÓRICA DE CAMPAÑAS", out body, "front__panel"));
            _history = new TableView();
            body.Add(_history.Root);
            _historyNote = Ui.Text(string.Empty, "front__note");
            body.Add(_historyNote);
            side.Add(Ui.Panel("PARTE DE CAMPAÑA", out body, "front__panel"));
            _reportTitle = Ui.Text(string.Empty, "front__heading");
            body.Add(_reportTitle);
            _reportText = Ui.Text(string.Empty, "cc-wrap", "record__report");
            body.Add(_reportText);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            CampaignRecordModel m = _model;
            if (m.Shape != _shape)
            {
                _shape = m.Shape;
                _version = -1;
                Rebuild(m);
            }

            if (m.Version == _version) return;
            _version = m.Version;
            Ui.SetText(_header, m.Available ? m.HeaderText : "REGISTRO DE CAMPAÑA NO DISPONIBLE EN ESTA PARTIDA.");
            Ui.SetText(_status, m.StatusText);
            Ui.SetText(_blank, m.BlankText);
            _blank.style.display = m.BlankText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _cards.Count && i < m.Cards.Count; i++) _cards[i].Bind(m.Cards[i]);
            for (int i = 0; i < _rows.Count; i++) _rows[i].Bind();
            _ledger.Bind(m.LedgerColumns, m.Ledger);
            Ui.SetText(_ledgerNote, m.LedgerNote);
            _history.Bind(m.HistoryColumns, m.History);
            Ui.SetText(_historyNote, m.HistoryNote);
            Ui.SetText(_reportTitle, m.ReportTitle);
            Ui.SetText(_reportText, m.ReportText);
        }

        private void Rebuild(CampaignRecordModel m)
        {
            _cardHost.Clear();
            _cards.Clear();
            for (int i = 0; i < m.Cards.Count; i++)
            {
                var card = new CardView(m.Cards[i], _hints);
                _cards.Add(card);
                _cardHost.Add(card.Root);
            }

            _blockHost.Clear();
            _rows.Clear();
            for (int b = 0; b < m.Blocks.Count; b++)
            {
                RecordBlock block = m.Blocks[b];
                VisualElement body;
                _blockHost.Add(Ui.Panel(block.Label, out body, "front__panel", "record__block"));
                for (int r = 0; r < block.Rows.Count; r++)
                {
                    var row = new RowView(block.Rows[r], _hints);
                    _rows.Add(row);
                    body.Add(row.Root);
                }
            }

            _ledger.Reset();
            _history.Reset();
        }

        private sealed class CardView
        {
            private readonly RecordCard _card;
            private readonly Label _value;
            private readonly Label _today;
            private readonly Label _note;

            public CardView(RecordCard card, HintLine hints)
            {
                _card = card;
                Root = Ui.Box("record__card");
                Ui.Toggle(Root, "record__card--adverse", card.Adverse);
                Root.Add(Ui.Text(card.Name, "record__card-name"));
                _value = Ui.Text(string.Empty, "record__card-value");
                Root.Add(_value);
                _today = Ui.Text(string.Empty, "record__card-line");
                Root.Add(_today);
                _note = Ui.Text(string.Empty, "record__card-line", "record__card-note");
                Root.Add(_note);
                hints.Attach(Root, () => card.Definition.Description.ToUpperInvariant());
            }

            public VisualElement Root { get; }

            public void Bind(RecordCard card)
            {
                if (!ReferenceEquals(card, _card)) return;
                Ui.SetText(_value, card.ValueText);
                Ui.SetText(_today, card.TodayText);
                Ui.SetText(_note, card.NoteText);
                Ui.Toggle(Root, "record__card--pace", card.Pace);
            }
        }

        private sealed class RowView
        {
            private readonly RecordRow _row;
            private readonly Label _total;
            private readonly Label _today;
            private readonly Label _average;
            private readonly Label _best;

            public RowView(RecordRow row, HintLine hints)
            {
                _row = row;
                Root = Ui.Box("record__row");
                Ui.Toggle(Root, "record__row--adverse", row.Adverse);
                Root.Add(Ui.Text(row.Name, "record__name"));
                _total = Ui.Text(string.Empty, "record__total");
                Root.Add(_total);
                _today = Ui.Text(string.Empty, "record__cell-text");
                Root.Add(_today);
                _average = Ui.Text(string.Empty, "record__cell-text");
                Root.Add(_average);
                _best = Ui.Text(string.Empty, "record__cell-text", "record__best");
                Root.Add(_best);
                hints.Attach(Root, () => row.Description.ToUpperInvariant());
            }

            public VisualElement Root { get; }

            public void Bind()
            {
                Ui.SetText(_total, _row.TotalText);
                Ui.SetText(_today, _row.TodayText);
                Ui.SetText(_average, _row.AverageText);
                Ui.SetText(_best, _row.BestText);
                Ui.Toggle(Root, "record__row--fresh", _row.Fresh);
                Ui.Toggle(Root, "record__row--blank", _row.Blank);
            }
        }

        /// <summary>Tabla de rótulo y columnas cortas: cabecera con las abreviaturas y filas reutilizadas.</summary>
        private sealed class TableView
        {
            private readonly VisualElement _head;
            private readonly List<Label> _headCells = new List<Label>();
            private readonly List<TableRowView> _rows = new List<TableRowView>();

            public TableView()
            {
                Root = Ui.Box("record__table");
                _head = Ui.Box("record__table-row", "record__table-row--head");
                Root.Add(_head);
            }

            public VisualElement Root { get; }

            public void Reset()
            {
                _head.Clear();
                _headCells.Clear();
                for (int i = 0; i < _rows.Count; i++) _rows[i].Root.RemoveFromHierarchy();
                _rows.Clear();
            }

            public void Bind(IReadOnlyList<string> columns, IReadOnlyList<RecordTableRow> rows)
            {
                if (_headCells.Count != columns.Count + 1)
                {
                    _head.Clear();
                    _headCells.Clear();
                    _headCells.Add(Ui.Text(string.Empty, "record__table-label"));
                    _head.Add(_headCells[0]);
                    for (int i = 0; i < columns.Count; i++)
                    {
                        Label cell = Ui.Text(string.Empty, "record__table-cell");
                        _headCells.Add(cell);
                        _head.Add(cell);
                    }
                }

                for (int i = 0; i < columns.Count; i++) Ui.SetText(_headCells[i + 1], columns[i]);
                while (_rows.Count < rows.Count)
                {
                    var row = new TableRowView(columns.Count);
                    _rows.Add(row);
                    Root.Add(row.Root);
                }

                for (int i = 0; i < _rows.Count; i++)
                {
                    bool visible = i < rows.Count;
                    _rows[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                    if (visible) _rows[i].Bind(rows[i]);
                }
            }
        }

        private sealed class TableRowView
        {
            private readonly Label _label;
            private readonly Label[] _cells;

            public TableRowView(int cells)
            {
                Root = Ui.Box("record__table-row");
                _label = Ui.Text(string.Empty, "record__table-label");
                Root.Add(_label);
                _cells = new Label[cells];
                for (int i = 0; i < cells; i++)
                {
                    _cells[i] = Ui.Text(string.Empty, "record__table-cell");
                    Root.Add(_cells[i]);
                }
            }

            public VisualElement Root { get; }

            public void Bind(RecordTableRow row)
            {
                Ui.SetText(_label, row.Label);
                for (int i = 0; i < _cells.Length; i++) Ui.SetText(_cells[i], i < row.Cells.Length ? row.Cells[i] : string.Empty);
                Ui.Toggle(Root, "record__table-row--emphasis", row.Emphasis);
                Ui.Toggle(Root, "record__table-row--partial", row.Partial);
            }
        }
    }
}
