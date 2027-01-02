using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.SaveSystem;

namespace Retaguardia.Presentation
{
    /// <summary>Pestaña ARCHIVO: estado del archivo de campaña y del último arranque.</summary>
    public sealed class ArchiveModel
    {
        private readonly List<KeyValuePair<string, string>> _rows = new List<KeyValuePair<string, string>>();
        private readonly TextComposer _text = new TextComposer();
        private readonly TextKey _storageKey = new TextKey();
        private readonly TextKey _savedKey = new TextKey();
        private string _storageText;
        private string _savedText;
        private int _row;

        public IReadOnlyList<KeyValuePair<string, string>> Rows => _rows;

        public string LastLoadText { get; private set; } = string.Empty;

        public string OfflineText { get; private set; } = string.Empty;

        public bool CanSave { get; private set; }

        public void Refresh(GameManager game, SaveGameService saves, LoadOutcome lastLoad)
        {
            // Filas compuestas (0.0.93): cada valor se escribe en el búfer del panel y conserva su cadena si dice lo
            // mismo que en el refresco anterior; la ruta del archivo y la fecha del último solo se rehacen si cambian.
            _row = 0;
            Put("VERSIÓN", GameVersion.Label);
            Put("SEMILLA DE CAMPAÑA", _text.Begin().Add(unchecked((long)game.Config.Seed), "X16"));
            Put("CICLO", _text.Begin().Add(game.Engine.CompletedTicks, "D"));
            Put("HORA DE CAMPAÑA", game.CurrentTime.AddTo(_text.Begin()));
            if (saves != null)
            {
                // La descripción de un almacén es fija para cada ranura: se pide de nuevo al cambiar de almacén o de ranura.
                string slot = saves.Options.Slot;
                if (_storageKey.Begin().AddRef(saves.Storage).AddRef(slot).Changed()) _storageText = Kept(saves.Storage.Describe(slot), _storageText);
                Put("ARCHIVO", _storageText);
                DateTime? saved = saves.LastSaveUtc;
                if (_savedKey.Begin().Add(saved.HasValue).Add(saved.HasValue ? saved.Value.Ticks : 0).Add(saved.HasValue ? (int)saved.Value.Kind : -1).Changed())
                {
                    _savedText = Kept(saved.HasValue
                        ? saved.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                        : "SIN ARCHIVO", _savedText);
                }

                Put("ÚLTIMO ARCHIVO", _savedText);
                TextComposer t = _text.Begin().Add((long)saves.SaveCount, "D");
                if (saves.FailureCount > 0) t.Add(" (").Add(saves.FailureCount).Add(" FALLIDOS)");
                Put("ARCHIVOS EN SESIÓN", t);
                if (saves.Options.AutosaveIntervalSeconds <= 0) Put("AUTOGUARDADO", "DESACTIVADO");
                else Put("AUTOGUARDADO", NumberFormatter.AddDuration(_text.Begin().Add("EN "), saves.SecondsUntilAutosave));
                Put("LÍMITE DE AUSENCIA", _text.Begin().Add(saves.Options.OfflineCapHours, "0.#").Add(" H"));
                Put("RÉGIMEN DE AUSENCIA", RegimeName(game, saves.Options.OfflineRegime));
                if (!string.IsNullOrEmpty(saves.LastError)) Put("ÚLTIMO FALLO", _text.Begin().AddUpperInvariant(saves.LastError));
            }

            if (_rows.Count > _row) _rows.RemoveRange(_row, _rows.Count - _row);
            CanSave = saves != null && game.State == GameState.Running;
            LastLoadText = AddDescription(_text.Begin(), lastLoad).Text(LastLoadText);
            OfflineText = lastLoad != null && lastLoad.PendingOffline != null
                ? "CÓMPUTO DE AUSENCIA EN CURSO"
                : lastLoad != null && lastLoad.Offline != null && lastLoad.Offline.Reported ? lastLoad.Offline.Summary : "SIN AUSENCIA COMPUTADA EN ESTA SESIÓN";
            HasAbsenceReport = lastLoad != null && lastLoad.Offline != null && lastLoad.Offline.Reported;
        }

        /// <summary>Hay parte de ausencia de la sesión que volver a abrir (0.0.92).</summary>
        public bool HasAbsenceReport { get; private set; }

        /// <summary>Nombre del régimen de ausencia: el del catálogo para una regla de alto (0.0.92).</summary>
        public static string RegimeName(GameManager game, string regime)
        {
            if (string.IsNullOrEmpty(regime) || regime == OfflineProgress.Full) return OfflineProgress.FullName;
            if (regime == OfflineProgress.None) return OfflineProgress.NoneName;
            GameCatalog catalog;
            AbsenceDefinition halt = game.Context.Services.TryGet(out catalog) && catalog.Absence != null ? catalog.Absence.Halt(regime) : null;
            return halt != null ? halt.Name : OfflineProgress.FullName;
        }

        public static string Describe(LoadOutcome load) => AddDescription(new TextComposer(), load).ToString();

        /// <summary>El texto de <see cref="Describe"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.93).</summary>
        private static TextComposer AddDescription(TextComposer into, LoadOutcome load)
        {
            if (load == null) return into.Add("CAMPAÑA NUEVA");
            if (load.ImportedFrom != null && load.Header != null)
            {
                return into.Add("CAMPAÑA IMPORTADA DESDE ").Add(load.ImportedFrom).Add(" (").Add(load.Header.CampaignTime).Add(", VERSIÓN ")
                    .Add(load.Header.GameVersion).Add("). SIN CÓMPUTO DE AUSENCIA");
            }

            switch (load.Status)
            {
                case LoadStatus.Loaded: return into.Add("CAMPAÑA RESTAURADA DE ").Add(load.Header.CampaignTime).Add(" (VERSIÓN ").Add(load.Header.GameVersion).Add(')');
                case LoadStatus.LoadedFromBackup: return into.Add("CAMPAÑA RESTAURADA DESDE RESPALDO (").Add(load.Header.CampaignTime).Add(')');
                case LoadStatus.Failed: return into.Add("ARCHIVO ILEGIBLE APARTADO. CAMPAÑA NUEVA");
                default: return into.Add("SIN ARCHIVO PREVIO. CAMPAÑA NUEVA");
            }
        }

        /// <summary>La cadena de antes si dice lo mismo: otro guardado en el mismo segundo escribe la misma fecha.</summary>
        private static string Kept(string now, string before) => string.Equals(now, before, StringComparison.Ordinal) ? before : now;

        /// <summary>Fila siguiente con un texto ya hecho.</summary>
        private void Put(string key, string value)
        {
            var row = new KeyValuePair<string, string>(key, value);
            if (_row == _rows.Count) _rows.Add(row);
            else _rows[_row] = row;
            _row++;
        }

        /// <summary>Fila siguiente con lo compuesto: conserva la cadena de la misma fila si dice lo mismo.</summary>
        private void Put(string key, TextComposer text)
        {
            string previous = _row < _rows.Count && string.Equals(_rows[_row].Key, key, StringComparison.Ordinal) ? _rows[_row].Value : null;
            Put(key, text.Text(previous));
        }
    }
}
