using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Numerics;
using Retaguardia.SaveSystem;

namespace Retaguardia.Presentation
{
    /// <summary>Pestaña ARCHIVO: estado del archivo de campaña y del último arranque.</summary>
    public sealed class ArchiveModel
    {
        private readonly List<KeyValuePair<string, string>> _rows = new List<KeyValuePair<string, string>>();

        public IReadOnlyList<KeyValuePair<string, string>> Rows => _rows;

        public string LastLoadText { get; private set; } = string.Empty;

        public string OfflineText { get; private set; } = string.Empty;

        public bool CanSave { get; private set; }

        public void Refresh(GameManager game, SaveGameService saves, LoadOutcome lastLoad)
        {
            _rows.Clear();
            _rows.Add(Row("VERSIÓN", GameVersion.Label));
            _rows.Add(Row("SEMILLA DE CAMPAÑA", game.Config.SeedHex));
            _rows.Add(Row("CICLO", game.Engine.CompletedTicks.ToString(CultureInfo.InvariantCulture)));
            _rows.Add(Row("HORA DE CAMPAÑA", game.CurrentTime.ToString()));
            if (saves != null)
            {
                _rows.Add(Row("ARCHIVO", saves.Storage.Describe(saves.Options.Slot)));
                _rows.Add(Row("ÚLTIMO ARCHIVO", saves.LastSaveUtc.HasValue
                    ? saves.LastSaveUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                    : "SIN ARCHIVO"));
                _rows.Add(Row("ARCHIVOS EN SESIÓN", saves.SaveCount.ToString(CultureInfo.InvariantCulture)
                    + (saves.FailureCount > 0 ? " (" + saves.FailureCount + " FALLIDOS)" : string.Empty)));
                _rows.Add(Row("AUTOGUARDADO", saves.Options.AutosaveIntervalSeconds <= 0
                    ? "DESACTIVADO"
                    : "EN " + NumberFormatter.FormatDuration(saves.SecondsUntilAutosave)));
                _rows.Add(Row("LÍMITE DE AUSENCIA", saves.Options.OfflineCapHours.ToString("0.#", CultureInfo.InvariantCulture) + " H"));
                if (!string.IsNullOrEmpty(saves.LastError)) _rows.Add(Row("ÚLTIMO FALLO", saves.LastError.ToUpperInvariant()));
            }

            CanSave = saves != null && game.State == GameState.Running;
            LastLoadText = Describe(lastLoad);
            OfflineText = lastLoad != null && lastLoad.Offline != null && lastLoad.Offline.Applied ? lastLoad.Offline.Summary : "SIN AUSENCIA COMPUTADA EN ESTA SESIÓN";
        }

        public static string Describe(LoadOutcome load)
        {
            if (load == null) return "CAMPAÑA NUEVA";
            if (load.ImportedFrom != null && load.Header != null)
            {
                return "CAMPAÑA IMPORTADA DESDE " + load.ImportedFrom + " (" + load.Header.CampaignTime + ", VERSIÓN " + load.Header.GameVersion + "). SIN CÓMPUTO DE AUSENCIA";
            }

            switch (load.Status)
            {
                case LoadStatus.Loaded: return "CAMPAÑA RESTAURADA DE " + load.Header.CampaignTime + " (VERSIÓN " + load.Header.GameVersion + ")";
                case LoadStatus.LoadedFromBackup: return "CAMPAÑA RESTAURADA DESDE RESPALDO (" + load.Header.CampaignTime + ")";
                case LoadStatus.Failed: return "ARCHIVO ILEGIBLE APARTADO. CAMPAÑA NUEVA";
                default: return "SIN ARCHIVO PREVIO. CAMPAÑA NUEVA";
            }
        }

        private static KeyValuePair<string, string> Row(string k, string v) => new KeyValuePair<string, string>(k, v);
    }
}
