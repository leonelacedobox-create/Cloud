using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Numerics;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Combat.Cadre;
using Retaguardia.Combat.Honours;
using Retaguardia.Progression.Doctrine;
using Retaguardia.Progression.Prestige;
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
                _rows.Add(Row("RÉGIMEN DE AUSENCIA", RegimeName(game, saves.Options.OfflineRegime)));
                if (!string.IsNullOrEmpty(saves.LastError)) _rows.Add(Row("ÚLTIMO FALLO", saves.LastError.ToUpperInvariant()));
            }

            CanSave = saves != null && game.State == GameState.Running;
            LastLoadText = Describe(lastLoad);
            OfflineText = lastLoad != null && lastLoad.PendingOffline != null
                ? "CÓMPUTO DE AUSENCIA EN CURSO"
                : lastLoad != null && lastLoad.Offline != null && lastLoad.Offline.Reported ? lastLoad.Offline.Summary : "SIN AUSENCIA COMPUTADA EN ESTA SESIÓN";
            HasAbsenceReport = lastLoad != null && lastLoad.Offline != null && lastLoad.Offline.Reported;
            RefreshAudit(game, lastLoad != null ? lastLoad.Audit : null);
        }

        private readonly List<KeyValuePair<string, string>> _auditRows = new List<KeyValuePair<string, string>>();
        private SaveAuditReport _audited;
        private long _legacyTick;

        /// <summary>Renglones del PARTE DE MIGRACIÓN (0.0.93): auditoría de la última carga.</summary>
        public IReadOnlyList<KeyValuePair<string, string>> AuditRows => _auditRows;

        /// <summary>Registros nuevos desde la versión del archivo y hallazgos de la auditoría, en texto de parte.</summary>
        public string AuditText { get; private set; } = string.Empty;

        /// <summary>Veredicto de la última carga; vacío si la sesión empezó con campaña nueva.</summary>
        public string AuditVerdict { get; private set; } = string.Empty;

        public bool AuditDamaged { get; private set; }

        /// <summary>
        /// Parte de migración (0.0.93). Se rehace solo cuando cambia la carga; el legado se lee del estado vivo, que es el
        /// que pasaría a la campaña siguiente.
        /// </summary>
        private void RefreshAudit(GameManager game, SaveAuditReport audit)
        {
            if (audit == null)
            {
                _audited = null;
                _auditRows.Clear();
                AuditVerdict = string.Empty;
                AuditDamaged = false;
                AuditText = "CAMPAÑA SIN CARGA DE ARCHIVO EN ESTA SESIÓN: NADA QUE AUDITAR";
                return;
            }

            long tick = game.Engine.CompletedTicks;
            if (ReferenceEquals(audit, _audited) && _auditRows.Count > 0)
            {
                // El legado cambia con la campaña: se relee una vez por minuto de campaña como mucho.
                if (tick - _legacyTick >= game.Config.TicksPerSecond || tick < _legacyTick)
                {
                    _legacyTick = tick;
                    _auditRows[4] = Row("LEGADO DE CAMPAÑA", LegacyLine(game, audit));
                }

                return;
            }

            _audited = audit;
            _legacyTick = tick;
            _auditRows.Clear();
            _auditRows.Add(Row("ORIGEN", "VERSIÓN " + (audit.FileVersion.Length > 0 ? audit.FileVersion : "SIN VERSIÓN") + " · ESQUEMA "
                + audit.FileSchema.ToString(CultureInfo.InvariantCulture) + " · " + audit.DirectionName));
            _auditRows.Add(Row("REGISTROS", audit.Restored + " RESTAURADOS · " + audit.New + " NUEVOS · " + audit.Missing + " AUSENTES"
                + (audit.Discarded > 0 ? " · " + audit.Discarded + " DESCARTADOS" : string.Empty)
                + (audit.Retained > 0 ? " · " + audit.Retained + " CONSERVADOS SIN LECTURA" : string.Empty)));
            _auditRows.Add(Row("CAMPOS COTEJADOS", SaveAuditReport.Thousands(audit.Compared) + " · " + audit.Lost + " PERDIDOS · " + audit.Altered + " ALTERADOS"));
            _auditRows.Add(Row("RECARGA", audit.ReloadName + (audit.ReloadChecked ? " (" + Math.Round(audit.ReloadMilliseconds).ToString(CultureInfo.InvariantCulture) + " MS)" : string.Empty)));
            _auditRows.Add(Row("LEGADO DE CAMPAÑA", LegacyLine(game, audit)));
            _auditRows.Add(Row("COPIA DE ORIGEN", audit.PreservedAs.Length > 0 ? "RANURA " + audit.PreservedAs.ToUpperInvariant()
                : audit.FromOtherVersion ? "NO CONSERVADA" : "NO NECESARIA: MISMA VERSIÓN"));
            _auditRows.Add(Row("VEREDICTO", audit.VerdictName));
            AuditVerdict = audit.VerdictName;
            AuditDamaged = audit.Verdict == SaveAuditVerdict.Damaged;

            var text = new System.Text.StringBuilder(256);
            if (audit.New > 0)
            {
                text.Append(audit.FromOtherVersion ? "REGISTROS NUEVOS DESDE " + audit.FileVersion + ", CON SU ESTADO INICIAL: " : "REGISTROS CON SU ESTADO INICIAL: ");
                var fresh = new List<SaveAuditEntry>();
                for (int i = 0; i < audit.Entries.Count; i++)
                {
                    if (audit.Entries[i].Status == SaveAuditStatus.New) fresh.Add(audit.Entries[i]);
                }

                // Por versión de alta: el orden en que llegaron los subsistemas.
                fresh.Sort((x, y) =>
                {
                    int c = GameVersion.Compare(x.Since, y.Since);
                    return c != 0 ? c : string.CompareOrdinal(x.Name, y.Name);
                });
                for (int i = 0; i < fresh.Count; i++)
                {
                    if (i > 0) text.Append(", ");
                    text.Append(fresh[i].Name);
                    if (fresh[i].Since.Length > 0) text.Append(" (").Append(fresh[i].Since).Append(')');
                }

                text.Append(". ");
            }

            if (audit.Findings.Count == 0)
            {
                text.Append("SIN HALLAZGOS: NINGÚN CAMPO DEL ARCHIVO SE HA PERDIDO NI HA CAMBIADO DE VALOR.");
            }
            else
            {
                text.Append("HALLAZGOS: ");
                for (int i = 0; i < audit.Findings.Count; i++)
                {
                    if (i > 0) text.Append(" / ");
                    text.Append(audit.Findings[i]);
                }

                text.Append('.');
            }

            AuditText = text.ToString();
        }

        /// <summary>Legado que pasaría hoy a la campaña siguiente, leído de los registros restaurados.</summary>
        public static string LegacyLine(GameManager game, SaveAuditReport audit)
        {
            var b = new System.Text.StringBuilder(160);
            b.Append(audit.LegacyName);
            PrestigeState prestige;
            DoctrineState doctrine;
            DoctrineTreeState tree;
            CadreState cadre;
            HonoursState honours;
            if (game.Context.Services.TryGet(out prestige)) b.Append(" · CAMPAÑA ").Append(prestige.Campaign).Append(", ").Append(prestige.TotalEarned).Append(" MÉRITOS");
            if (game.Context.Services.TryGet(out doctrine)) b.Append(" · ").Append(doctrine.CodifiedCount()).Append(" EXPEDIENTES CODIFICADOS");
            if (game.Context.Services.TryGet(out tree)) b.Append(" · ").Append(tree.RanksAdopted()).Append(" RANGOS DEL ÁRBOL");
            if (game.Context.Services.TryGet(out cadre)) b.Append(" · ").Append(cadre.Members.Count).Append(" VETERANOS");
            if (game.Context.Services.TryGet(out honours)) b.Append(" · ").Append(honours.HeldCount()).Append(" CONDECORACIONES");
            return b.ToString();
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
