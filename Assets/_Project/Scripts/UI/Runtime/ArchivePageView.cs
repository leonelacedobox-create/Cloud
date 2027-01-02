using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Pestaña ARCHIVO en dos modos. MANDO Y ARCHIVO: repliegue estratégico con la valoración del Alto Mando y su orden
    /// en dos pasos (0.0.60) y contratos en la columna izquierda; estado del archivo de campaña con el guardado manual,
    /// hoja de servicios, diario del Alto Mando, último arranque y parte de ausencia en la derecha. REGISTRO DE CAMPAÑA
    /// (0.0.80): cifras, marcas, rachas, diario de jornadas y hoja histórica de campañas. Desde 0.0.83, bajo el archivo de
    /// campaña, el panel EXPORTACIÓN E IMPORTACIÓN. Desde 0.0.93, el PARTE DE MIGRACIÓN con la auditoría de la última carga.
    /// </summary>
    internal sealed class ArchivePageView
    {
        private readonly ArchiveModel _model;
        private readonly VisualElement _table;
        private readonly List<KeyValueView> _rows = new List<KeyValueView>();
        private readonly Label _lastLoad;
        private readonly Label _offline;
        private readonly VisualElement _auditTable;
        private readonly List<KeyValueView> _auditRows = new List<KeyValueView>();
        private readonly Label _auditText;
        private readonly Button _showAbsence;
        private readonly Button _save;
        private readonly PrestigePanelView _prestige;
        private readonly ScenarioPanelView _scenario;
        private readonly ContractPanelView _contracts;
        private readonly CampaignRecordModel _recordModel;
        private readonly CampaignRecordView _records;
        private readonly VisualElement _columns;
        private readonly Button _showArchive;
        private readonly Button _showRecords;
        private readonly TransferPanelView _transfer;
        private int _mode;

        public ArchivePageView(ArchiveModel model, PrestigeModel prestige, ContractModel contracts, CampaignRecordModel records, HintLine hints, Action save,
            PrestigeActions actions, ContractActions contractActions, TransferModel transfer, TransferActions transferActions, Action showAbsence = null,
            ScenarioModel scenario = null, Action reviewScenario = null, Action newCampaign = null)
        {
            _model = model;
            _recordModel = records;
            Root = Ui.Box("archive__page");
            VisualElement modes = Ui.Box("front__postures", "archive__modes");
            _showArchive = Ui.Command("MANDO Y ARCHIVO", () => SetMode(0), "front__button", "fuel__regime-button");
            hints.Attach(_showArchive, () => "REPLIEGUE ESTRATÉGICO, CONTRATOS DEL ALTO MANDO, ARCHIVO DE CAMPAÑA Y GUARDADO.");
            modes.Add(_showArchive);
            _showRecords = Ui.Command("REGISTRO DE CAMPAÑA", () => SetMode(1), "front__button", "fuel__regime-button");
            hints.Attach(_showRecords, () => "CIFRAS DE LA CAMPAÑA: MUNICIÓN, CARGA, BAJAS, TIEMPO SOSTENIDO; MEJOR JORNADA, RACHAS Y CAMPAÑAS ANTERIORES.");
            modes.Add(_showRecords);
            Root.Add(modes);
            _columns = Ui.Box("page-columns", "prestige");
            Root.Add(_columns);
            _records = new CampaignRecordView(records, hints);
            Root.Add(_records.Root);

            ScrollView left = Ui.Scroll("column", "prestige__column");
            _columns.Add(left);
            ScrollView right = Ui.Scroll("column", "prestige__column");
            _columns.Add(right);

            VisualElement side = right.contentContainer;
            side.Add(Ui.Panel("ARCHIVO DE CAMPAÑA", out _table));
            VisualElement buttons = Ui.Box("actions");
            _save = Ui.Command("GUARDAR AHORA", save, "cc-button--primary");
            _save.style.marginLeft = 0;
            buttons.Add(_save);
            _table.parent.Add(buttons);
            _transfer = new TransferPanelView(transfer, hints, transferActions);
            side.Add(_transfer.Root);

            // 0.0.95: escenario de la campaña en curso, a la cabeza de la columna de mando.
            if (scenario != null)
            {
                _scenario = new ScenarioPanelView(scenario, hints, reviewScenario, newCampaign);
                left.contentContainer.Add(_scenario.Root);
            }

            _prestige = new PrestigePanelView(prestige, hints, actions, left.contentContainer, side);
            _contracts = new ContractPanelView(contracts, hints, contractActions);
            left.contentContainer.Add(_contracts.Root);

            VisualElement body;
            side.Add(Ui.Panel("ÚLTIMO ARRANQUE", out body));
            _lastLoad = Ui.Text(string.Empty, "cc-wrap");
            body.Add(_lastLoad);
            side.Add(Ui.Panel("PARTE DE MIGRACIÓN", out _auditTable));
            hints.Attach(_auditTable, () => "AUDITORÍA DE LA ÚLTIMA CARGA: VERSIÓN DEL ARCHIVO, REGISTROS RESTAURADOS Y NUEVOS, CAMPOS COTEJADOS, RECARGA DE COMPROBACIÓN Y LEGADO DE CAMPAÑA.");
            _auditText = Ui.Text(string.Empty, "cc-wrap");
            _auditTable.parent.Add(_auditText);
            side.Add(Ui.Panel("PARTE DE AUSENCIA", out body));
            _offline = Ui.Text(string.Empty, "cc-wrap");
            body.Add(_offline);
            if (showAbsence != null)
            {
                _showAbsence = Ui.Command("VER PARTE DE AUSENCIA", showAbsence);
                _showAbsence.style.marginLeft = 0;
                hints.Attach(_showAbsence, () => "VUELVE A ABRIR EL PARTE DE AUSENCIA DE LA SESIÓN: SECCIONES, RENGLONES Y PARTES INMEDIATOS Y FLASH RECIBIDOS.");
                body.Add(_showAbsence);
            }
        }

        public VisualElement Root { get; }

        /// <summary>0: MANDO Y ARCHIVO; 1: REGISTRO DE CAMPAÑA.</summary>
        public int Mode => _mode;

        /// <summary>Repintado por cuadro del panel de exportación e importación (plazo de confirmación), solo si cambió.</summary>
        public void RefreshTransfer()
        {
            if (_mode == 0) _transfer.Refresh();
        }

        public void SetMode(int mode)
        {
            _mode = mode == 1 ? 1 : 0;
            _recordModel.Active = _mode == 1;
        }

        public void Refresh()
        {
            Ui.Toggle(_showArchive, "fuel__regime-button--on", _mode == 0);
            Ui.Toggle(_showRecords, "fuel__regime-button--on", _mode == 1);
            _columns.style.display = _mode == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _records.Root.style.display = _mode == 1 ? DisplayStyle.Flex : DisplayStyle.None;
            if (_mode == 1)
            {
                _records.Refresh();
                return;
            }

            _scenario?.Refresh();

            IReadOnlyList<KeyValuePair<string, string>> rows = _model.Rows;
            while (_rows.Count < rows.Count)
            {
                var view = new KeyValueView();
                _rows.Add(view);
                _table.Add(view.Root);
            }

            for (int i = 0; i < _rows.Count; i++)
            {
                bool visible = i < rows.Count;
                _rows[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) _rows[i].Bind(rows[i]);
            }

            Bind(_auditTable, _auditRows, _model.AuditRows);
            Ui.SetText(_auditText, _model.AuditText);
            Ui.Toggle(_auditText, "archive__audit--damaged", _model.AuditDamaged);
            Ui.SetText(_lastLoad, _model.LastLoadText);
            Ui.SetText(_offline, _model.OfflineText);
            if (_showAbsence != null) _showAbsence.SetEnabled(_model.HasAbsenceReport);
            _save.SetEnabled(_model.CanSave);
            _transfer.Refresh();
            _prestige.Refresh();
            _contracts.Refresh();
        }

        private static void Bind(VisualElement table, List<KeyValueView> views, IReadOnlyList<KeyValuePair<string, string>> rows)
        {
            while (views.Count < rows.Count)
            {
                var view = new KeyValueView();
                views.Add(view);
                table.Add(view.Root);
            }

            for (int i = 0; i < views.Count; i++)
            {
                bool visible = i < rows.Count;
                views[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) views[i].Bind(rows[i]);
            }
        }

        private sealed class KeyValueView
        {
            private readonly Label _key;
            private readonly Label _value;

            public KeyValueView()
            {
                Root = Ui.Box("kv");
                _key = Ui.Text(string.Empty, "kv__key");
                _value = Ui.Text(string.Empty, "kv__value");
                Root.Add(_key);
                Root.Add(_value);
            }

            public VisualElement Root { get; }

            public void Bind(KeyValuePair<string, string> row)
            {
                Ui.SetText(_key, row.Key);
                Ui.SetText(_value, row.Value);
            }
        }
    }
}
