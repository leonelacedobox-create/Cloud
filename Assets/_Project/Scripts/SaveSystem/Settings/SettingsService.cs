using System;
using System.Collections.Generic;
using Retaguardia.Core.Json;

namespace Retaguardia.SaveSystem.Settings
{
    /// <summary>Cómo quedaron los ajustes al abrir la consola.</summary>
    public enum SettingsLoadStatus
    {
        /// <summary>Sin archivo: ajustes de reglamento.</summary>
        Defaults,

        /// <summary>Archivo leído sin avisos.</summary>
        Loaded,

        /// <summary>Archivo leído; algún valor no se admitió y quedó en el reglamento.</summary>
        Repaired,

        /// <summary>Archivo ilegible; se leyó la copia de respaldo.</summary>
        FromBackup,

        /// <summary>Archivo y respaldo ilegibles: el archivo se aparta y quedan los ajustes de reglamento.</summary>
        Quarantined,
    }

    /// <summary>
    /// Archivo de los AJUSTES DE MANDO (0.0.71), separado de la campaña: una ranura propia del almacén de partidas
    /// (escritura atómica con respaldo). Un archivo ilegible no impide abrir la consola: se lee el respaldo o, si
    /// tampoco sirve, se aparta para su examen y rigen los ajustes de reglamento.
    /// </summary>
    public sealed class SettingsService
    {
        public const string Slot = "ajustes";

        public const string Callsign = "AJUSTES DE MANDO";

        private readonly ISaveStorage _storage;
        private readonly List<string> _warnings = new List<string>();

        public SettingsService(ISaveStorage storage, CommandSettings settings)
        {
            _storage = storage ?? throw new ArgumentNullException(nameof(storage));
            Settings = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        public CommandSettings Settings { get; }

        public SettingsLoadStatus Status { get; private set; } = SettingsLoadStatus.Defaults;

        /// <summary>Avisos de la última carga.</summary>
        public IReadOnlyList<string> Warnings => _warnings;

        /// <summary>Nombre del archivo apartado en la última carga (null si ninguno).</summary>
        public string QuarantinedAs { get; private set; }

        public int Saves { get; private set; }

        /// <summary>Segundos reales desde el arranque en que se archivó por última vez (lo fija el anfitrión).</summary>
        public double LastSavedAt { get; private set; } = -1;

        /// <summary>El archivo ha de reescribirse aunque no haya cambios (se leyó del respaldo).</summary>
        private bool _rewrite;

        public string Where => _storage.Describe(Slot);

        public SettingsLoadStatus Load()
        {
            _rewrite = false;
            _warnings.Clear();
            QuarantinedAs = null;
            if (!_storage.Exists(Slot))
            {
                Settings.Restore(null);
                Settings.MarkSaved();
                return Status = SettingsLoadStatus.Defaults;
            }

            string error = null;
            if (_storage.TryRead(Slot, out string text) && TryApply(text, out error))
            {
                Settings.MarkSaved();
                return Status = _warnings.Count > 0 ? SettingsLoadStatus.Repaired : SettingsLoadStatus.Loaded;
            }

            string first = error ?? "ARCHIVO ILEGIBLE";
            _warnings.Clear();
            if (_storage.TryReadBackup(Slot, out string backup) && TryApply(backup, out _))
            {
                _warnings.Insert(0, "ARCHIVO DE AJUSTES ILEGIBLE (" + first + "); SE LEE EL RESPALDO.");
                // El respaldo pasa a ser el archivo al momento; el estado sigue diciendo de dónde se leyó.
                Settings.MarkSaved();
                Status = SettingsLoadStatus.FromBackup;
                _rewrite = true;
                Save(-1);
                return Status;
            }

            QuarantinedAs = _storage.Quarantine(Slot);
            Settings.Restore(null);
            Settings.MarkSaved();
            _warnings.Clear();
            _warnings.Add("ARCHIVO DE AJUSTES ILEGIBLE (" + first + "); APARTADO" + (QuarantinedAs != null ? " COMO " + System.IO.Path.GetFileName(QuarantinedAs) : string.Empty)
                          + ". AJUSTES DE REGLAMENTO.");
            return Status = SettingsLoadStatus.Quarantined;
        }

        /// <summary>Archiva los ajustes si hay cambios (o siempre, con <paramref name="force"/>). Devuelve si escribió.</summary>
        public bool Save(double now, bool force = false)
        {
            if (!force && !Settings.Dirty && !_rewrite) return false;
            _storage.Write(Slot, JsonWriter.Write(Settings.Capture()));
            Settings.MarkSaved();
            _rewrite = false;
            Saves++;
            LastSavedAt = now;
            return true;
        }

        /// <summary>Parte de carga para la radio: "AJUSTES DE MANDO CARGADOS: 3 FUERA DE REGLAMENTO."</summary>
        public string Report()
        {
            int changed = Settings.ChangedCount;
            string body = changed == 0 ? "TODOS DE REGLAMENTO" : changed + " FUERA DE REGLAMENTO";
            switch (Status)
            {
                case SettingsLoadStatus.Defaults:
                    return "AJUSTES DE MANDO DE REGLAMENTO: SIN ARCHIVO DE AJUSTES.";
                case SettingsLoadStatus.Loaded:
                    return "AJUSTES DE MANDO CARGADOS: " + body + ".";
                case SettingsLoadStatus.Repaired:
                    return "AJUSTES DE MANDO CARGADOS CON " + _warnings.Count + (_warnings.Count == 1 ? " AVISO: " : " AVISOS: ") + string.Join(" ", _warnings) + " " + body + ".";
                case SettingsLoadStatus.FromBackup:
                    return "AJUSTES DE MANDO DEL RESPALDO: " + string.Join(" ", _warnings) + " " + body + ".";
                default:
                    return string.Join(" ", _warnings);
            }
        }

        private bool TryApply(string text, out string error)
        {
            error = null;
            JsonObject doc;
            int schema;
            try
            {
                doc = JsonReader.ParseObject(text);
                schema = doc.GetInt("schema", 0);
            }
            catch (Exception ex) when (ex is JsonException || ex is InvalidCastException || ex is FormatException || ex is OverflowException)
            {
                error = "FORMATO NO VÁLIDO";
                return false;
            }

            if (schema < 1 || schema > CommandSettings.Schema)
            {
                error = "ESQUEMA " + schema + " NO ADMITIDO";
                return false;
            }

            _warnings.AddRange(Settings.Restore(doc));
            return true;
        }
    }
}
