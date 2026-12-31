using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes del panel de exportación e importación (las cursa el anfitrión de la consola).</summary>
    internal sealed class TransferActions
    {
        public Action Copy;
        public Action WriteFile;
        public Action OpenFolder;
        public Action Paste;
        public Action<string> Examine;
        public Action Recover;
        public Action Import;
        public Action Cancel;
    }

    /// <summary>
    /// Panel EXPORTACIÓN E IMPORTACIÓN de la pestaña ARCHIVO (0.0.83): estado de la última exportación, carpeta y campaña
    /// apartada; órdenes de copiar el código, escribir la hoja, abrir la carpeta, pegar un código y recuperar la apartada;
    /// archivos de la carpeta con EXAMINAR; ficha de la partida examinada con IMPORTAR en dos pasos y CANCELAR. Solo repinta
    /// cuando cambia la revisión del modelo.
    /// </summary>
    internal sealed class TransferPanelView
    {
        private readonly TransferModel _model;
        private readonly TransferActions _actions;
        private readonly VisualElement _table;
        private readonly List<Label[]> _rows = new List<Label[]>();
        private readonly Button _copy;
        private readonly Button _file;
        private readonly Button _recover;
        private readonly Label _status;
        private readonly VisualElement _files;
        private readonly Label _filesEmpty;
        private readonly List<FileRow> _fileRows = new List<FileRow>();
        private readonly VisualElement _preview;
        private readonly VisualElement _previewTable;
        private readonly List<Label[]> _previewRows = new List<Label[]>();
        private readonly Label _impact;
        private readonly Button _import;
        private int _shown = int.MinValue;

        public TransferPanelView(TransferModel model, HintLine hints, TransferActions actions)
        {
            _model = model;
            _actions = actions;
            VisualElement body;
            Root = Ui.Panel("EXPORTACIÓN E IMPORTACIÓN", out body, "transfer");
            _table = Ui.Box("transfer__table");
            body.Add(_table);

            VisualElement export = Ui.Box("actions", "transfer__actions");
            _copy = Ui.Command("COPIAR CÓDIGO", () => actions.Copy?.Invoke(), "cc-button--primary");
            _copy.style.marginLeft = 0;
            hints.Attach(_copy, () => "COPIA AL PORTAPAPELES EL CÓDIGO DE LA CAMPAÑA EN CURSO: TEXTO EN BASE64 CON CRC, PARA GUARDARLO FUERA DEL JUEGO.");
            export.Add(_copy);
            _file = Ui.Command("EXPORTAR A ARCHIVO", () => actions.WriteFile?.Invoke());
            hints.Attach(_file, () => "ESCRIBE LA HOJA DE CAMPAÑA (.RTG) EN LA CARPETA DE EXPORTACIÓN: CABECERA LEGIBLE Y CÓDIGO EN LÍNEAS DE 76 CARACTERES.");
            export.Add(_file);
            Button folder = Ui.Command("ABRIR CARPETA", () => actions.OpenFolder?.Invoke());
            hints.Attach(folder, () => "ABRE LA CARPETA DE EXPORTACIÓN. DEJE AHÍ UNA HOJA .RTG O UN ARCHIVO DE PARTIDA .JSON PARA IMPORTARLO.");
            export.Add(folder);
            body.Add(export);

            VisualElement import = Ui.Box("actions", "transfer__actions");
            Button paste = Ui.Command("PEGAR CÓDIGO", () => actions.Paste?.Invoke());
            paste.style.marginLeft = 0;
            hints.Attach(paste, () => "EXAMINA EL CÓDIGO DEL PORTAPAPELES SIN TOCAR LA CAMPAÑA EN CURSO: CRC, SUMA DE CONTROL, FORMATO Y ESQUEMA.");
            import.Add(paste);
            _recover = Ui.Command("RECUPERAR APARTADA", () => actions.Recover?.Invoke());
            hints.Attach(_recover, () => "EXAMINA LA CAMPAÑA APARTADA POR LA ÚLTIMA IMPORTACIÓN PARA VOLVER A ELLA. LA EN CURSO PASARÍA A APARTADA.");
            import.Add(_recover);
            body.Add(import);

            _status = Ui.Text(string.Empty, "cc-wrap", "transfer__status");
            body.Add(_status);

            body.Add(Ui.Text("CARPETA DE EXPORTACIÓN", "front__title"));
            _files = Ui.Box("transfer__files");
            _filesEmpty = Ui.Text("SIN HOJAS NI ARCHIVOS DE PARTIDA EN LA CARPETA", "transfer__empty");
            _files.Add(_filesEmpty);
            body.Add(_files);

            _preview = Ui.Box("transfer__preview");
            _preview.Add(Ui.Text("PARTIDA EXAMINADA", "front__title"));
            _previewTable = Ui.Box("transfer__table");
            _preview.Add(_previewTable);
            _impact = Ui.Text(string.Empty, "cc-wrap", "transfer__impact");
            _preview.Add(_impact);
            VisualElement confirm = Ui.Box("actions", "transfer__actions");
            _import = Ui.Command("IMPORTAR", () => actions.Import?.Invoke(), "cc-button--primary");
            _import.style.marginLeft = 0;
            hints.Attach(_import, () => "DOS PASOS: IMPORTAR ARMA LA ORDEN Y CONFIRMAR, ANTES DE 10 S, LA CURSA. LA CAMPAÑA EN CURSO QUEDA APARTADA.");
            confirm.Add(_import);
            Button cancel = Ui.Command("CANCELAR", () => actions.Cancel?.Invoke());
            hints.Attach(cancel, () => "DESCARTA LA PARTIDA EXAMINADA. LA CAMPAÑA EN CURSO SIGUE SIN CAMBIOS.");
            confirm.Add(cancel);
            _preview.Add(confirm);
            body.Add(_preview);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            _copy.SetEnabled(_model.CanExport);
            _file.SetEnabled(_model.CanExport);
            _recover.SetEnabled(_model.HasPrevious);
            if (_model.Revision == _shown) return;
            _shown = _model.Revision;

            Bind(_table, _rows, _model.Rows);
            Ui.SetText(_status, _model.StatusText);
            Ui.Toggle(_status, "transfer__status--done", _model.StatusTone == TransferTone.Done);
            Ui.Toggle(_status, "transfer__status--fault", _model.StatusTone == TransferTone.Fault);
            _status.style.display = string.IsNullOrEmpty(_model.StatusText) ? DisplayStyle.None : DisplayStyle.Flex;

            IReadOnlyList<CampaignFileEntry> files = _model.Files;
            while (_fileRows.Count < files.Count)
            {
                var row = new FileRow(_actions);
                _fileRows.Add(row);
                _files.Add(row.Root);
            }

            for (int i = 0; i < _fileRows.Count; i++)
            {
                bool visible = i < files.Count;
                _fileRows[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) _fileRows[i].Bind(files[i]);
            }

            _filesEmpty.style.display = files.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;

            bool staged = _model.CanImport;
            _preview.style.display = staged ? DisplayStyle.Flex : DisplayStyle.None;
            if (!staged) return;
            Bind(_previewTable, _previewRows, _model.PreviewRows);
            Ui.SetText(_impact, _model.ImpactText);
            if (_import.text != _model.ImportLabel) _import.text = _model.ImportLabel;
            Ui.Toggle(_import, "transfer__import--armed", _model.Armed);
        }

        private static void Bind(VisualElement table, List<Label[]> rows, IReadOnlyList<KeyValuePair<string, string>> data)
        {
            while (rows.Count < data.Count)
            {
                VisualElement kv = Ui.Box("kv");
                var labels = new[] { Ui.Text(string.Empty, "kv__key"), Ui.Text(string.Empty, "kv__value") };
                kv.Add(labels[0]);
                kv.Add(labels[1]);
                table.Add(kv);
                rows.Add(labels);
            }

            for (int i = 0; i < rows.Count; i++)
            {
                bool visible = i < data.Count;
                rows[i][0].parent.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (!visible) continue;
                Ui.SetText(rows[i][0], data[i].Key);
                Ui.SetText(rows[i][1], data[i].Value);
            }
        }

        private sealed class FileRow
        {
            private readonly Label _text;
            private string _name = string.Empty;

            public FileRow(TransferActions actions)
            {
                Root = Ui.Box("transfer__file");
                _text = Ui.Text(string.Empty, "transfer__file-name");
                Root.Add(_text);
                Root.Add(Ui.Command("EXAMINAR", () => actions.Examine?.Invoke(_name), "transfer__file-button"));
            }

            public VisualElement Root { get; }

            public void Bind(CampaignFileEntry f)
            {
                _name = f.Name;
                Ui.SetText(_text, TransferModel.FileText(f));
            }
        }
    }
}
