using System;
using System.Collections.Generic;
using Retaguardia.Core.Json;
using Retaguardia.Data.Definitions;
using Retaguardia.SaveSystem.Settings;

namespace Retaguardia.SaveSystem.Instruction
{
    /// <summary>
    /// Archivo del avance de la instrucción inicial (0.0.76): una ranura propia del almacén de partidas, como los ajustes
    /// de mando (escritura atómica con respaldo). Un archivo ilegible no detiene la consola: se lee el respaldo o, si
    /// tampoco sirve, se aparta y la instrucción empieza de nuevo.
    /// </summary>
    public sealed class InstructionService
    {
        public const string Slot = "instruccion";

        private readonly ISaveStorage _storage;
        private readonly InstructionCatalog _catalog;
        private readonly List<string> _warnings = new List<string>();
        private bool _rewrite;

        public InstructionService(ISaveStorage storage, InstructionRecord record, InstructionCatalog catalog)
        {
            _storage = storage ?? throw new ArgumentNullException(nameof(storage));
            Record = record ?? throw new ArgumentNullException(nameof(record));
            _catalog = catalog;
        }

        public InstructionRecord Record { get; }

        /// <summary>Mismos estados que el archivo de ajustes: reglamento, leído, reparado, del respaldo o apartado.</summary>
        public SettingsLoadStatus Status { get; private set; } = SettingsLoadStatus.Defaults;

        public IReadOnlyList<string> Warnings => _warnings;

        public string QuarantinedAs { get; private set; }

        public int Saves { get; private set; }

        public string Where => _storage.Describe(Slot);

        public SettingsLoadStatus Load()
        {
            _rewrite = false;
            _warnings.Clear();
            QuarantinedAs = null;
            if (!_storage.Exists(Slot))
            {
                Record.Restore(null, _catalog);
                return Status = SettingsLoadStatus.Defaults;
            }

            string error = null;
            if (_storage.TryRead(Slot, out string text) && TryApply(text, out error))
            {
                if (_warnings.Count > 0) _rewrite = true;
                return Status = _warnings.Count > 0 ? SettingsLoadStatus.Repaired : SettingsLoadStatus.Loaded;
            }

            string first = error ?? "ARCHIVO ILEGIBLE";
            _warnings.Clear();
            if (_storage.TryReadBackup(Slot, out string backup) && TryApply(backup, out _))
            {
                _warnings.Insert(0, "ARCHIVO DE INSTRUCCIÓN ILEGIBLE (" + first + "); SE LEE EL RESPALDO.");
                Status = SettingsLoadStatus.FromBackup;
                _rewrite = true;
                Save();
                return Status;
            }

            QuarantinedAs = _storage.Quarantine(Slot);
            Record.Restore(null, _catalog);
            _warnings.Clear();
            _warnings.Add("ARCHIVO DE INSTRUCCIÓN ILEGIBLE (" + first + "); APARTADO"
                          + (QuarantinedAs != null ? " COMO " + System.IO.Path.GetFileName(QuarantinedAs) : string.Empty)
                          + ". LA INSTRUCCIÓN EMPIEZA DE NUEVO.");
            return Status = SettingsLoadStatus.Quarantined;
        }

        /// <summary>Archiva el avance si hay cambios (o siempre, con <paramref name="force"/>). Devuelve si escribió.</summary>
        public bool Save(bool force = false)
        {
            if (!force && !Record.Dirty && !_rewrite) return false;
            _storage.Write(Slot, JsonWriter.Write(Record.Capture()));
            Record.MarkSaved();
            _rewrite = false;
            Saves++;
            return true;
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

            if (schema < 1 || schema > InstructionRecord.Schema)
            {
                error = "ESQUEMA " + schema + " NO ADMITIDO";
                return false;
            }

            try
            {
                _warnings.AddRange(Record.Restore(doc, _catalog));
            }
            catch (Exception ex) when (ex is InvalidCastException || ex is FormatException || ex is OverflowException)
            {
                error = "ANOTACIONES ILEGIBLES";
                return false;
            }

            return true;
        }
    }
}
