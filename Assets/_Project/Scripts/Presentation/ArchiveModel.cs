using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Text;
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
            // Filas compuestas (0.0.96): cada valor se escribe en el búfer del panel y conserva su cadena si dice lo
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
                // El legado cambia con la campaña: se relee una vez por minuto de campaña como mucho. Se compone en el
                // búfer del panel (0.0.96) y conserva la cadena de antes si dice lo mismo.
                if (tick - _legacyTick >= game.Config.TicksPerSecond || tick < _legacyTick)
                {
                    _legacyTick = tick;
                    _auditRows[4] = Row("LEGADO DE CAMPAÑA", ComposeLegacy(game, audit).Text(_auditRows[4].Value));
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
            _auditRows.Add(Row("LEGADO DE CAMPAÑA", ComposeLegacy(game, audit).ToString()));
            _auditRows.Add(Row("COPIA DE ORIGEN", audit.PreservedAs.Length > 0 ? SaveGameService.SlotLabel(audit.PreservedAs)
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

        /// <summary>
        /// Lo mismo que <see cref="LegacyLine"/>, compuesto en el búfer del panel (0.0.96): la relectura de cada minuto
        /// no crea cadenas intermedias, ni siquiera la del nombre del legado.
        /// </summary>
        private TextComposer ComposeLegacy(GameManager game, SaveAuditReport audit)
        {
            TextComposer t = _text.Begin();
            if (audit.LegacyIntact) t.Add("ÍNTEGRO (").Add(audit.LegacyRecords).Add(" REGISTROS)");
            else t.Add("CON DAÑOS");
            PrestigeState prestige;
            DoctrineState doctrine;
            DoctrineTreeState tree;
            CadreState cadre;
            HonoursState honours;
            if (game.Context.Services.TryGet(out prestige)) t.Add(" · CAMPAÑA ").Add(prestige.Campaign).Add(", ").Add(prestige.TotalEarned).Add(" MÉRITOS");
            if (game.Context.Services.TryGet(out doctrine)) t.Add(" · ").Add(doctrine.CodifiedCount()).Add(" EXPEDIENTES CODIFICADOS");
            if (game.Context.Services.TryGet(out tree)) t.Add(" · ").Add(tree.RanksAdopted()).Add(" RANGOS DEL ÁRBOL");
            if (game.Context.Services.TryGet(out cadre)) t.Add(" · ").Add(cadre.Members.Count).Add(" VETERANOS");
            if (game.Context.Services.TryGet(out honours)) t.Add(" · ").Add(honours.HeldCount()).Add(" CONDECORACIONES");
            return t;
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

        public static string Describe(LoadOutcome load) => AddDescription(new TextComposer(), load).ToString();

        /// <summary>El texto de <see cref="Describe"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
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

        /// <summary>Renglón del parte de migración de la 0.0.93 de la base.</summary>
        private static KeyValuePair<string, string> Row(string k, string v) => new KeyValuePair<string, string>(k, v);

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
