using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Persistence;
using Retaguardia.SaveSystem;

namespace Retaguardia.Presentation
{
    /// <summary>Tono de la línea de estado del panel de exportación e importación.</summary>
    public enum TransferTone
    {
        Info,
        Done,
        Fault,
    }

    /// <summary>
    /// Panel EXPORTACIÓN E IMPORTACIÓN de la pestaña ARCHIVO (0.0.83). La consola no toca el portapapeles ni el disco:
    /// recibe de este modelo el código que copiar o la hoja que escribir y le entrega el texto pegado o leído.
    /// <list type="bullet">
    /// <item>Exportar: código de campaña de la partida en curso, para el portapapeles o la carpeta de exportación.</item>
    /// <item>Importar: se examina sin tocar nada (CRC, suma de control, formato, esquema) y se muestra su ficha. La orden
    /// va en dos pasos: IMPORTAR arma y CONFIRMAR IMPORTACIÓN, antes de <see cref="ArmSeconds"/> s, la cursa. La campaña en
    /// curso queda apartada como campaña previa, recuperable por la misma vía.</item>
    /// </list>
    /// </summary>
    public sealed class TransferModel
    {
        /// <summary>Plazo en tiempo real para confirmar una importación armada.</summary>
        public const double ArmSeconds = 10;

        /// <summary>Archivos de la carpeta de exportación que muestra el panel.</summary>
        public const int MaxFiles = 6;

        /// <summary>Origen de una importación desde la campaña apartada.</summary>
        public const string PreviousSource = "CAMPAÑA APARTADA";

        private readonly List<KeyValuePair<string, string>> _rows = new List<KeyValuePair<string, string>>();
        private readonly List<KeyValuePair<string, string>> _preview = new List<KeyValuePair<string, string>>();
        private readonly List<CampaignFileEntry> _files = new List<CampaignFileEntry>();
        private double _armedAt = -1;
        private int _previousSeen = int.MinValue;

        public IReadOnlyList<KeyValuePair<string, string>> Rows => _rows;

        public IReadOnlyList<KeyValuePair<string, string>> PreviewRows => _preview;

        public IReadOnlyList<CampaignFileEntry> Files => _files;

        /// <summary>Último código exportado en la sesión (la consola lo copia al portapapeles).</summary>
        public string LastCode { get; private set; }

        public SaveHeader LastHeader { get; private set; }

        public int Exports { get; private set; }

        public string ExportText { get; private set; } = "SIN EXPORTACIÓN EN ESTA SESIÓN";

        public string FolderText { get; private set; } = "SIN CARPETA DE EXPORTACIÓN";

        public string PreviousText { get; private set; } = "NINGUNA";

        public bool HasPrevious { get; private set; }

        /// <summary>Importación examinada y pendiente de orden (null si no hay).</summary>
        public TransferPreview Staged { get; private set; }

        public bool Armed => _armedAt >= 0 && Staged != null && Staged.Valid;

        public bool CanImport => Staged != null && Staged.Valid;

        public bool CanExport { get; private set; }

        public string StatusText { get; private set; } = string.Empty;

        public TransferTone StatusTone { get; private set; }

        /// <summary>Lo que hará la importación con la campaña en curso.</summary>
        public string ImpactText { get; private set; } = string.Empty;

        /// <summary>Texto del botón de importación: IMPORTAR, o CONFIRMAR IMPORTACIÓN (N S) armado.</summary>
        public string ImportLabel { get; private set; } = "IMPORTAR";

        /// <summary>Sube con cada cambio que la vista deba repintar.</summary>
        public int Revision { get; private set; }

        /// <summary>Código de campaña de la partida en curso (null si no se pudo; el motivo, en la línea de estado).</summary>
        public string Export(GameManager game, SaveGameService saves)
        {
            if (game == null || saves == null || game.State != GameState.Running)
            {
                Status("EXPORTACIÓN NO DISPONIBLE: NÚCLEO DETENIDO", TransferTone.Fault);
                return null;
            }

            SaveHeader header;
            string code;
            try
            {
                code = saves.ExportCode(game, out header);
            }
            catch (Exception ex) when (ex is SaveDataException || ex is InvalidOperationException || ex is ArgumentException)
            {
                Status("EXPORTACIÓN FALLIDA: " + ex.Message.ToUpperInvariant(), TransferTone.Fault);
                return null;
            }

            LastCode = code;
            LastHeader = header;
            Exports++;
            ExportText = header.CampaignTime + " · " + Count(code.Length) + " CARACTERES · HUELLA " + CampaignCode.Fingerprint(code);
            Revision++;
            return code;
        }

        /// <summary>La consola copió el último código al portapapeles.</summary>
        public void Copied()
        {
            if (LastCode == null) return;
            Status("CÓDIGO DE CAMPAÑA COPIADO AL PORTAPAPELES: " + ExportText + ". GUÁRDELO FUERA DEL JUEGO COMO COPIA DE SEGURIDAD", TransferTone.Done);
        }

        /// <summary>Hoja de exportación del último código, para escribirla en un archivo.</summary>
        public string Sheet() => LastCode == null ? null : CampaignCode.Sheet(LastCode, LastHeader);

        /// <summary>Resultado de escribir la hoja en la carpeta de exportación.</summary>
        public void Written(string name, string error)
        {
            if (string.IsNullOrEmpty(error)) Status("HOJA DE CAMPAÑA ESCRITA: " + name + " (" + ExportText + ")", TransferTone.Done);
            else Status("HOJA DE CAMPAÑA NO ESCRITA: " + error.ToUpperInvariant(), TransferTone.Fault);
        }

        /// <summary>Examina el texto pegado o leído; no toca la campaña en curso.</summary>
        public TransferPreview Stage(string input, string source, GameManager current)
        {
            _armedAt = -1;
            Staged = CampaignTransfer.Inspect(input, source);
            _preview.Clear();
            ImpactText = string.Empty;
            TransferPreview p = Staged;
            if (!p.Valid)
            {
                Status("IMPORTACIÓN RECHAZADA (" + p.Source + "): " + p.Error, TransferTone.Fault);
                Label();
                return p;
            }

            SaveHeader h = p.Header;
            _preview.Add(Row("ORIGEN", p.Source + (p.RawJson ? " · ARCHIVO DE PARTIDA EN JSON" : " · CÓDIGO DE " + Count(p.InputChars) + " CARACTERES")));
            _preview.Add(Row("HUELLA", p.Fingerprint));
            _preview.Add(Row("VERSIÓN", h.GameVersion + (p.OtherVersion ? " (EN CURSO " + GameVersion.Current + ")" : string.Empty)));
            _preview.Add(Row("HORA DE CAMPAÑA", h.CampaignTime));
            _preview.Add(Row("CICLO", h.Tick.ToString(CultureInfo.InvariantCulture)));
            _preview.Add(Row("SEMILLA", GameSnapshot.Hex(h.Seed)));
            _preview.Add(Row("ARCHIVADA", h.SavedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " · " + h.Reason));
            _preview.Add(Row("PARTIDA", (p.SaveBytes / 1024.0).ToString("0", CultureInfo.InvariantCulture) + " KB · ESQUEMA " + h.Schema
                + (p.PendingMigrations > 0 ? " (" + p.PendingMigrations + " MIGRACIONES)" : string.Empty)));

            string same = current != null && current.Config.Seed == h.Seed ? "MISMA CAMPAÑA (MISMA SEMILLA). " : string.Empty;
            ImpactText = same + (current != null
                ? "LA CAMPAÑA EN CURSO (" + current.CurrentTime + ") QUEDARÁ APARTADA COMO CAMPAÑA PREVIA. "
                : string.Empty) + "SIN CÓMPUTO DE AUSENCIA: LA CAMPAÑA SIGUE DESDE " + h.CampaignTime + ".";
            Status("PARTIDA EXAMINADA Y CONFORME (" + p.Source + "). PULSE IMPORTAR Y CONFIRME ANTES DE " + ArmSeconds.ToString("0", CultureInfo.InvariantCulture) + " S", TransferTone.Info);
            Label();
            return p;
        }

        /// <summary>No hubo texto que examinar (archivo ilegible, sin campaña apartada).</summary>
        public void Refuse(string source, string error)
        {
            _armedAt = -1;
            Staged = null;
            _preview.Clear();
            ImpactText = string.Empty;
            Status("IMPORTACIÓN RECHAZADA (" + (source ?? "?") + "): " + (error ?? "SIN TEXTO"), TransferTone.Fault);
            Label();
        }

        /// <summary>Primer paso arma; el segundo, dentro del plazo, devuelve true y la consola cursa la importación.</summary>
        public bool Confirm(double now)
        {
            if (!CanImport) return false;
            if (!Armed || now - _armedAt > ArmSeconds)
            {
                _armedAt = now;
                Label(now);
                Status("IMPORTACIÓN ARMADA. CONFIRME ANTES DE " + ArmSeconds.ToString("0", CultureInfo.InvariantCulture) + " S O CANCELE", TransferTone.Info);
                return false;
            }

            _armedAt = -1;
            Label();
            return true;
        }

        public void Cancel()
        {
            if (Staged == null && _armedAt < 0) return;
            Staged = null;
            _armedAt = -1;
            _preview.Clear();
            ImpactText = string.Empty;
            Status("IMPORTACIÓN CANCELADA. LA CAMPAÑA EN CURSO SIGUE SIN CAMBIOS", TransferTone.Info);
            Label();
        }

        /// <summary>Resultado de una importación que no se ejecutó (si se ejecuta, la consola se rehace sobre la nueva campaña).</summary>
        public void Failed(string detail)
        {
            _armedAt = -1;
            Status(string.IsNullOrEmpty(detail) ? "IMPORTACIÓN NO DISPONIBLE" : detail, TransferTone.Fault);
            Label();
        }

        /// <summary>Plazo de confirmación, filas de estado y campaña apartada (esta solo se relee al cambiar de archivo).</summary>
        public void Refresh(GameManager game, SaveGameService saves, double now)
        {
            if (_armedAt >= 0 && now - _armedAt > ArmSeconds)
            {
                _armedAt = -1;
                Status("PLAZO DE CONFIRMACIÓN VENCIDO. LA CAMPAÑA EN CURSO SIGUE SIN CAMBIOS", TransferTone.Info);
            }

            Label(now);
            CanExport = game != null && saves != null && game.State == GameState.Running;
            int revision = saves != null ? saves.PreviousRevision : -1;
            if (revision != _previousSeen)
            {
                _previousSeen = revision;
                string previous;
                if (saves != null && saves.TryReadPrevious(out previous))
                {
                    TransferPreview p = CampaignTransfer.Inspect(previous, PreviousSource);
                    HasPrevious = p.Valid;
                    PreviousText = p.Valid
                        ? p.Header.CampaignTime + " · ARCHIVADA " + p.Header.SavedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
                        : "ILEGIBLE: " + p.Error;
                }
                else
                {
                    HasPrevious = false;
                    PreviousText = "NINGUNA";
                }

                Revision++;
            }

            _rows.Clear();
            _rows.Add(Row("ÚLTIMA EXPORTACIÓN", ExportText));
            _rows.Add(Row("CARPETA", FolderText));
            _rows.Add(Row("CAMPAÑA APARTADA", PreviousText));
        }

        /// <summary>Archivos de la carpeta de exportación (la consola los lista al abrir la pestaña y tras escribir).</summary>
        public void SetFiles(string folder, IReadOnlyList<CampaignFileEntry> files)
        {
            FolderText = string.IsNullOrEmpty(folder) ? "SIN CARPETA DE EXPORTACIÓN" : folder;
            _files.Clear();
            if (files != null)
            {
                for (int i = 0; i < files.Count && _files.Count < MaxFiles; i++) _files.Add(files[i]);
            }

            Revision++;
        }

        public static string FileText(CampaignFileEntry f)
        {
            return f.Name + " · " + (f.Bytes / 1024.0).ToString("0", CultureInfo.InvariantCulture) + " KB · "
                + f.ModifiedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        }

        private void Label(double now = double.NaN)
        {
            string label = "IMPORTAR";
            if (Armed)
            {
                double left = double.IsNaN(now) ? ArmSeconds : Math.Max(0, ArmSeconds - (now - _armedAt));
                label = "CONFIRMAR IMPORTACIÓN (" + Math.Ceiling(left).ToString("0", CultureInfo.InvariantCulture) + " S)";
            }

            if (label != ImportLabel)
            {
                ImportLabel = label;
                Revision++;
            }
        }

        private void Status(string text, TransferTone tone)
        {
            StatusText = text;
            StatusTone = tone;
            Revision++;
        }

        private static string Count(int n) => n.ToString("#,0", CultureInfo.InvariantCulture).Replace(',', ' ');

        private static KeyValuePair<string, string> Row(string k, string v) => new KeyValuePair<string, string>(k, v);
    }
}
