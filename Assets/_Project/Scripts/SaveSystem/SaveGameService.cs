using System;
using System.Collections.Generic;
using System.IO;
using Retaguardia.Core;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Timing;

namespace Retaguardia.SaveSystem
{
    /// <summary>Parámetros de archivo y progreso fuera de línea.</summary>
    public sealed class SaveOptions
    {
        public string Slot { get; set; } = "save";

        /// <summary>Intervalo de autoguardado en segundos reales (0 = desactivado).</summary>
        public double AutosaveIntervalSeconds { get; set; } = 60;

        /// <summary>Máximo de tiempo fuera de línea que se simula al cargar.</summary>
        public double OfflineCapHours { get; set; } = 24;

        /// <summary>Por debajo de este tiempo de ausencia no se aplica recuperación.</summary>
        public double OfflineMinimumSeconds { get; set; } = 30;

        /// <summary>Ciclos por bloque durante la recuperación fuera de línea.</summary>
        public long OfflineChunkTicks { get; set; } = 6000;

        public bool ApplyOfflineProgress { get; set; } = true;

        /// <summary>
        /// Régimen de ausencia (0.0.92): «full» computa hasta el límite, «none» no computa y el identificador de una regla de
        /// alto de absence.json detiene el cómputo en el minuto del suceso.
        /// </summary>
        public string OfflineRegime { get; set; } = OfflineProgress.Full;

        /// <summary>Una campaña archivada en pausa por el mando no computa la ausencia (0.0.92).</summary>
        public bool OfflineRespectPause { get; set; } = true;

        /// <summary>
        /// La carga deja la recuperación pendiente en <see cref="LoadOutcome.PendingOffline"/> para que el anfitrión la
        /// avance por tramos con el avance a la vista, sin congelar el cuadro (0.0.92).
        /// </summary>
        public bool DeferOfflineProgress { get; set; }

        /// <summary>
        /// Auditoría de carga (0.0.93): coteja la partida restaurada con el archivo campo a campo y clasifica cada registro
        /// con el catálogo de persistencia. Desactivarla solo tiene sentido en bancos de pruebas de rendimiento.
        /// </summary>
        public bool AuditOnLoad { get; set; } = true;

        /// <summary>Cuándo se hace la recarga de comprobación en un núcleo gemelo (0.0.93).</summary>
        public SaveReloadCheck ReloadCheck { get; set; } = SaveReloadCheck.OtherVersions;

        /// <summary>
        /// Conservar en la ranura de origen el archivo de otra versión antes de reescribirlo (0.0.93): una sola copia, la del
        /// último cambio de versión, para poder volver a ella.
        /// </summary>
        public bool PreserveOrigin { get; set; } = true;
    }

    /// <summary>Recarga de comprobación de la auditoría de carga (0.0.93).</summary>
    public enum SaveReloadCheck
    {
        Never = 0,

        /// <summary>Solo para archivos de otra versión (donde hay migración o registros nuevos).</summary>
        OtherVersions = 1,

        Always = 2,
    }

    public enum SaveReason
    {
        Manual = 0,
        Autosave = 1,
        Shutdown = 2,
        Suspend = 3,

        /// <summary>Campaña nueva tras el repliegue estratégico (0.0.60): sustituye al archivo de la anterior.</summary>
        Regroup = 4,

        /// <summary>Código de campaña exportado (0.0.83); no se escribe en ranura.</summary>
        Export = 5,

        /// <summary>Campaña importada (0.0.83), escrita en la ranura principal.</summary>
        Import = 6,

        /// <summary>Campaña en curso apartada antes de una importación (0.0.83), en la ranura previa.</summary>
        BeforeImport = 7,

        /// <summary>Campaña en curso apartada antes de abrir una campaña nueva (0.0.95), en la ranura previa.</summary>
        BeforeNewCampaign = 8,

        /// <summary>Campaña nueva por orden del mando (0.0.95), sin legado: sustituye al archivo de la anterior.</summary>
        NewCampaign = 9,
    }

    public enum LoadStatus
    {
        NoSave = 0,
        Loaded = 1,
        LoadedFromBackup = 2,
        Failed = 3,
    }

    public sealed class LoadOutcome
    {
        public LoadStatus Status { get; internal set; }

        public GameManager Game { get; internal set; }

        public SaveHeader Header { get; internal set; }

        public OfflineReport Offline { get; internal set; }

        /// <summary>Recuperación de ausencia que el anfitrión avanza por tramos (con <see cref="SaveOptions.DeferOfflineProgress"/>).</summary>
        public OfflineCatchUp PendingOffline { get; internal set; }

        /// <summary>Cierra la recuperación pendiente (la avanzada hasta aquí) y deja su parte en <see cref="Offline"/>.</summary>
        public OfflineReport FinishOffline()
        {
            if (PendingOffline == null) return Offline;
            Offline = PendingOffline.Finish();
            PendingOffline = null;
            return Offline;
        }

        public IReadOnlyList<string> Warnings { get; internal set; } = Array.Empty<string>();

        public IReadOnlyList<string> Migrations { get; internal set; } = Array.Empty<string>();

        public string Error { get; internal set; }

        public string QuarantinedAs { get; internal set; }

        /// <summary>Origen de la partida si llegó por importación (0.0.83): PORTAPAPELES, un archivo o la campaña apartada.</summary>
        public string ImportedFrom { get; internal set; }

        /// <summary>Parte de la auditoría de carga (0.0.93); nulo si la auditoría está desactivada.</summary>
        public SaveAuditReport Audit { get; internal set; }
    }

    /// <summary>
    /// Servicio de archivo de campaña: guardado manual y automático, carga con verificación de
    /// integridad, respaldo y migración, y aplicación del progreso fuera de línea. Independiente
    /// del motor: el host de Unity lo alimenta con el tiempo real de cada cuadro.
    /// </summary>
    public sealed class SaveGameService
    {
        public const string Callsign = "ARCHIVO DE CAMPAÑA";

        private readonly ISaveStorage _storage;
        private readonly Func<DateTime> _utcNow;
        private readonly SaveMigrator _migrator;
        private double _sinceAutosave;

        public SaveGameService(ISaveStorage storage, SaveOptions options = null, Func<DateTime> utcNow = null, SaveMigrator migrator = null)
        {
            _storage = Guard.NotNull(storage, nameof(storage));
            Options = options ?? new SaveOptions();
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
            _migrator = migrator ?? new SaveMigrator();
        }

        public SaveOptions Options { get; }

        public ISaveStorage Storage => _storage;

        public DateTime? LastSaveUtc { get; private set; }

        public int SaveCount { get; private set; }

        public int FailureCount { get; private set; }

        public string LastError { get; private set; }

        public double SecondsUntilAutosave => Options.AutosaveIntervalSeconds <= 0 ? double.PositiveInfinity : Math.Max(0, Options.AutosaveIntervalSeconds - _sinceAutosave);

        public bool HasSave => _storage.Exists(Options.Slot);

        /// <summary>Sufijo de la ranura de la campaña apartada por una importación (0.0.83).</summary>
        public const string PreviousSuffix = "-previa";

        /// <summary>Ranura de la campaña apartada: la que estaba en curso cuando se importó otra.</summary>
        public string PreviousSlot => Options.Slot + PreviousSuffix;

        /// <summary>Sube con cada escritura de la campaña apartada (la consola solo la relee cuando cambia).</summary>
        public int PreviousRevision { get; private set; }

        public int ExportCount { get; private set; }

        public int ImportCount { get; private set; }

        public bool TryReadPrevious(out string text) => _storage.TryRead(PreviousSlot, out text);

        /// <summary>Sufijo de la ranura de origen (0.0.93): el archivo de otra versión tal como llegó, antes de reescribirlo.</summary>
        public const string OriginSuffix = "-origen";

        /// <summary>Ranura de origen: copia del último archivo cargado de otra versión.</summary>
        public string OriginSlot => Options.Slot + OriginSuffix;

        /// <summary>
        /// Rótulo de una ranura para el operador (0.0.94): «RANURA DE ORIGEN» para la copia del archivo de otra versión,
        /// «RANURA PRINCIPAL» para la de la partida en curso y el nombre de la ranura en las demás. El nombre del archivo
        /// en disco no cambia.
        /// </summary>
        public static string SlotLabel(string slot)
        {
            if (string.IsNullOrEmpty(slot)) return "RANURA SIN NOMBRE";
            if (slot.EndsWith(OriginSuffix, StringComparison.Ordinal)) return "RANURA DE ORIGEN";
            if (slot == new SaveOptions().Slot) return "RANURA PRINCIPAL";
            return "RANURA " + slot.ToUpperInvariant();
        }

        public bool TryReadOrigin(out string text) => _storage.TryRead(OriginSlot, out text);

        /// <summary>
        /// Fábrica de núcleos para la recarga de comprobación (0.0.93): sin registros de radio, transcripciones ni sondas
        /// del anfitrión, para que el gemelo no escriba en ninguna parte. Sin ella, la recarga no se comprueba.
        /// </summary>
        public Func<GameConfig, GameManager> AuditFactory { get; set; }

        /// <summary>Último parte de auditoría de carga (0.0.93).</summary>
        public SaveAuditReport LastAudit { get; private set; }

        /// <summary>
        /// Código de campaña de la partida en curso (0.0.83): el mismo archivo que el guardado, comprimido y en Base64, con
        /// su cabecera. No escribe en ninguna ranura.
        /// </summary>
        public string ExportCode(GameManager game, out SaveHeader header)
        {
            Guard.NotNull(game, nameof(game));
            if (game.State != GameState.Running && game.State != GameState.Shutdown)
            {
                throw new InvalidOperationException("Estado del núcleo no exportable: " + game.State + ".");
            }

            JsonObject doc = SaveDocument.Build(game, _utcNow(), "EXPORT", CommanderSpeed(game));
            header = SaveDocument.ReadHeader(doc);
            string text = JsonWriter.Write(doc, false);
            string code = CampaignCode.Encode(text);
            ExportCount++;
            if (game.State == GameState.Running)
            {
                game.Log.Routine(LogChannel.System, Callsign, "CAMPAÑA EXPORTADA: " + header.CampaignTime + ", CICLO " + header.Tick
                    + ". CÓDIGO DE " + code.Length + " CARACTERES (" + CampaignCode.Kb(System.Text.Encoding.UTF8.GetByteCount(text))
                    + " DE PARTIDA), HUELLA " + CampaignCode.Fingerprint(code));
            }

            return code;
        }

        /// <summary>
        /// Importa una partida examinada (0.0.83). Primero aparta la campaña en curso en la ranura previa (si no puede,
        /// no sigue); después la carga y arranca sin cómputo de ausencia, con la semilla de la partida, y la escribe en la
        /// ranura principal. El anfitrión retira la campaña anterior y sigue con el núcleo devuelto. Si la carga falla, la
        /// campaña en curso sigue y la apartada queda como copia de seguridad.
        /// </summary>
        /// <summary>
        /// Aparta la campaña en curso en la ranura previa antes de abrir una campaña nueva (0.0.95). Devuelve si quedó
        /// apartada; si no, el motivo en texto de parte y nada ha cambiado.
        /// </summary>
        public bool StashPrevious(GameManager current, out string detail)
        {
            detail = string.Empty;
            if (current == null || !(current.State == GameState.Running || current.State == GameState.Shutdown))
            {
                detail = "SIN CAMPAÑA EN CURSO";
                return false;
            }

            try
            {
                _storage.Write(PreviousSlot, Serialize(current, SaveReason.BeforeNewCampaign));
                PreviousRevision++;
                detail = current.CurrentTime.ToString();
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
            {
                detail = "LA CAMPAÑA EN CURSO NO PUDO APARTARSE (" + ex.Message.ToUpperInvariant() + ")";
                return false;
            }
        }

        public ImportOutcome Import(GameManager current, TransferPreview preview, Func<GameConfig, GameManager> factory, GameConfig template)
        {
            Guard.NotNull(factory, nameof(factory));
            Guard.NotNull(template, nameof(template));
            var outcome = new ImportOutcome();
            if (preview == null || !preview.Valid)
            {
                outcome.Detail = "IMPORTACIÓN RECHAZADA: " + (preview == null ? "SIN PARTIDA EXAMINADA" : preview.Error);
                return outcome;
            }

            if (current != null && (current.State == GameState.Running || current.State == GameState.Shutdown))
            {
                try
                {
                    _storage.Write(PreviousSlot, Serialize(current, SaveReason.BeforeImport));
                    PreviousRevision++;
                    outcome.PreviousArchived = true;
                    outcome.PreviousTime = current.CurrentTime.ToString();
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
                {
                    outcome.Detail = "IMPORTACIÓN CANCELADA: LA CAMPAÑA EN CURSO NO PUDO APARTARSE (" + ex.Message.ToUpperInvariant() + "). NADA HA CAMBIADO";
                    return outcome;
                }
            }

            var load = new LoadOutcome();
            string error;
            if (!TryLoadText(preview.SaveText, factory, template, load, out error, false))
            {
                outcome.Detail = "IMPORTACIÓN RECHAZADA AL CARGAR: " + error.ToUpperInvariant() + ". LA CAMPAÑA EN CURSO SIGUE";
                return outcome;
            }

            load.Status = LoadStatus.Loaded;
            load.ImportedFrom = preview.Source;
            GameManager game = load.Game;
            ImportCount++;
            game.Log.Priority(LogChannel.System, Callsign, "CAMPAÑA IMPORTADA DESDE " + preview.Source + ": " + load.Header.CampaignTime
                + ", CICLO " + load.Header.Tick + ", VERSIÓN " + load.Header.GameVersion + ", HUELLA " + preview.Fingerprint
                + ". SIN CÓMPUTO DE AUSENCIA" + (outcome.PreviousArchived ? ". CAMPAÑA ANTERIOR APARTADA (" + outcome.PreviousTime + ")" : string.Empty));
            outcome.Load = load;
            outcome.Game = game;
            outcome.Executed = true;
            outcome.Saved = Save(game, SaveReason.Import);
            outcome.Detail = "CAMPAÑA IMPORTADA: " + load.Header.CampaignTime + (outcome.PreviousArchived ? ". ANTERIOR APARTADA (" + outcome.PreviousTime + ")" : string.Empty)
                + (outcome.Saved ? string.Empty : ". NO ARCHIVADA: " + (LastError ?? "?").ToUpperInvariant());
            return outcome;
        }

        /// <summary>
        /// Serializa la partida en el formato de archivo (también para exportación). Desde 0.0.56 en JSON
        /// compacto, sin sangría: el archivo ocupa unas 2,7 veces menos y se escribe antes en cada
        /// autoguardado. Las partidas con sangría de versiones anteriores se leen igual.
        /// </summary>
        public string Serialize(GameManager game, SaveReason reason)
        {
            return JsonWriter.Write(SaveDocument.Build(game, _utcNow(), reason.ToString().ToUpperInvariant(), CommanderSpeed(game)), false);
        }

        /// <summary>
        /// Velocidad del mando que se archiva (0.0.92). Por defecto la del núcleo; el anfitrión da la anterior a una pausa que
        /// no ordenó el mando (PAUSA SIN FOCO), para que esa pausa no se tome por una orden.
        /// </summary>
        public Func<GameManager, SimSpeed> SpeedProbe { get; set; }

        private SimSpeed CommanderSpeed(GameManager game) => SpeedProbe != null ? SpeedProbe(game) : game.Speed;

        /// <summary>Guarda la partida. Devuelve false y registra el fallo sin lanzar excepción.</summary>
        public bool Save(GameManager game, SaveReason reason)
        {
            Guard.NotNull(game, nameof(game));
            if (game.State != GameState.Running && game.State != GameState.Shutdown)
            {
                LastError = "Estado del núcleo no archivable: " + game.State + ".";
                FailureCount++;
                return false;
            }

            try
            {
                string text = Serialize(game, reason);
                _storage.Write(Options.Slot, text);
                LastSaveUtc = _utcNow();
                SaveCount++;
                LastError = null;
                _sinceAutosave = 0;
                if (reason == SaveReason.Manual && game.State == GameState.Running)
                {
                    game.Log.Routine(LogChannel.System, Callsign, "CAMPAÑA ARCHIVADA: " + game.CurrentTime + ", CICLO " + game.Engine.CompletedTicks);
                }
                else if (reason == SaveReason.Regroup && game.State == GameState.Running)
                {
                    game.Log.Routine(LogChannel.System, Callsign, "CAMPAÑA NUEVA ARCHIVADA TRAS EL REPLIEGUE ESTRATÉGICO. SEMILLA " + game.Config.SeedHex);
                }

                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
            {
                FailureCount++;
                LastError = ex.Message;
                if (game.State == GameState.Running)
                {
                    game.Log.Priority(LogChannel.System, Callsign, "FALLO DE ARCHIVO (" + reason.ToString().ToUpperInvariant() + "): " + ex.Message);
                }

                return false;
            }
        }

        /// <summary>Planificador de autoguardado por tiempo real. Devuelve true si guardó en esta llamada.</summary>
        public bool Update(GameManager game, double realDeltaSeconds)
        {
            if (Options.AutosaveIntervalSeconds <= 0 || game == null || game.State != GameState.Running)
            {
                return false;
            }

            _sinceAutosave += Math.Max(0, realDeltaSeconds);
            if (_sinceAutosave < Options.AutosaveIntervalSeconds)
            {
                return false;
            }

            _sinceAutosave = 0;
            return Save(game, SaveReason.Autosave);
        }

        /// <summary>
        /// Carga la ranura configurada. <paramref name="factory"/> crea un núcleo SIN arrancar a
        /// partir de la configuración (con la semilla de la partida); el servicio lo arranca
        /// restaurando la instantánea y aplica el progreso fuera de línea.
        /// Si el archivo principal es ilegible se intenta el respaldo; si ambos fallan, el
        /// archivo se aparta y el resultado es <see cref="LoadStatus.Failed"/> sin núcleo.
        /// </summary>
        public LoadOutcome Load(Func<GameConfig, GameManager> factory, GameConfig template)
        {
            Guard.NotNull(factory, nameof(factory));
            Guard.NotNull(template, nameof(template));
            var outcome = new LoadOutcome();
            string text;
            if (!_storage.TryRead(Options.Slot, out text))
            {
                outcome.Status = LoadStatus.NoSave;
                return outcome;
            }

            string primaryError;
            if (TryLoadText(text, factory, template, outcome, out primaryError, Options.ApplyOfflineProgress, true))
            {
                outcome.Status = LoadStatus.Loaded;
                return outcome;
            }

            string backupError = "sin respaldo";
            string backup;
            if (_storage.TryReadBackup(Options.Slot, out backup) && TryLoadText(backup, factory, template, outcome, out backupError, Options.ApplyOfflineProgress, true))
            {
                outcome.Status = LoadStatus.LoadedFromBackup;
                outcome.Error = primaryError;
                outcome.Game.Log.Immediate(LogChannel.System, Callsign,
                    "ARCHIVO PRINCIPAL ILEGIBLE (" + primaryError + "). CAMPAÑA RESTAURADA DESDE RESPALDO DE " + outcome.Header.CampaignTime);
                return outcome;
            }

            outcome.Status = LoadStatus.Failed;
            outcome.Error = primaryError + " / respaldo: " + backupError;
            outcome.QuarantinedAs = _storage.Quarantine(Options.Slot);
            return outcome;
        }

        private bool TryLoadText(string text, Func<GameConfig, GameManager> factory, GameConfig template, LoadOutcome outcome, out string error, bool offline, bool preserve = false)
        {
            GameManager game = null;
            try
            {
                JsonObject doc = SaveDocument.Parse(text);
                SaveHeader header = SaveDocument.ReadHeader(doc);
                List<string> migrations = _migrator.Migrate(doc);

                GameConfig config = template.Clone();
                config.Seed = header.Seed;
                game = factory(config);
                if (game == null) throw new InvalidOperationException("La fábrica no devolvió un núcleo.");
                // Un archivo de una versión posterior conserva los datos que esta no sabe leer (0.0.93).
                bool newer = GameVersion.IsNewer(header.GameVersion);
                RestoreContext restore = game.StartFromSnapshot(doc.GetObject("game"), newer);
                if (restore == null || game.State != GameState.Running)
                {
                    throw new SaveDataException("El núcleo no arrancó tras la restauración (" + game.State + ").");
                }

                for (int i = 0; i < migrations.Count; i++)
                {
                    game.Log.Routine(LogChannel.System, Callsign, "PARTIDA MIGRADA: " + migrations[i]);
                }

                outcome.Audit = null;
                if (Options.AuditOnLoad)
                {
                    SaveAuditReport audit = SaveAudit.Inspect(doc.GetObject("game"), header, game, restore);
                    bool reload = Options.ReloadCheck == SaveReloadCheck.Always || (Options.ReloadCheck == SaveReloadCheck.OtherVersions && audit.FromOtherVersion);
                    if (reload && AuditFactory != null) SaveAudit.VerifyReload(audit, game, AuditFactory);
                    if (preserve && Options.PreserveOrigin && audit.FromOtherVersion) Preserve(game, text, header, audit);
                    outcome.Audit = audit;
                    LastAudit = audit;
                    if (audit.FromOtherVersion || audit.Verdict != SaveAuditVerdict.Intact)
                    {
                        game.Log.Priority(LogChannel.System, Callsign, audit.Summary);
                        for (int i = 0; i < audit.Findings.Count; i++) game.Log.Routine(LogChannel.System, Callsign, "AUDITORÍA: " + audit.Findings[i]);
                    }
                    else
                    {
                        game.Log.Routine(LogChannel.System, Callsign, audit.Summary);
                    }
                }

                outcome.Game = game;
                outcome.Header = header;
                outcome.Warnings = restore.Warnings;
                outcome.Migrations = migrations;
                LastSaveUtc = header.SavedAtUtc;
                if (offline)
                {
                    double elapsed = (_utcNow() - header.SavedAtUtc).TotalSeconds;
                    if (elapsed < 0)
                    {
                        game.Log.Priority(LogChannel.System, Callsign, "RELOJ DEL SISTEMA ANTERIOR AL ÚLTIMO ARCHIVO. SIN RECUPERACIÓN DE AUSENCIA");
                        elapsed = 0;
                    }

                    if (Options.DeferOfflineProgress)
                    {
                        outcome.PendingOffline = new OfflineCatchUp(game, elapsed, Options, header.ArchivedPaused);
                    }
                    else
                    {
                        outcome.Offline = OfflineProgress.Run(game, elapsed, Options, header.ArchivedPaused);
                    }
                }

                error = null;
                return true;
            }
            catch (Exception ex) when (ex is SaveDataException || ex is JsonException || ex is InvalidOperationException || ex is ArgumentException)
            {
                if (game != null && game.State != GameState.Shutdown)
                {
                    game.Dispose();
                }

                error = ex.Message;
                return false;
            }
        }

        public bool DeleteSave() => _storage.Delete(Options.Slot);

        /// <summary>
        /// Copia de origen (0.0.93): el archivo de otra versión, tal como llegó, a la ranura de origen antes de que el primer
        /// archivo de esta versión lo sustituya. Si no puede escribirse, la carga sigue y el parte lo dice.
        /// </summary>
        private void Preserve(GameManager game, string text, SaveHeader header, SaveAuditReport audit)
        {
            try
            {
                _storage.Write(OriginSlot, text);
                audit.PreservedAs = OriginSlot;
                game.Log.Routine(LogChannel.System, Callsign, "ARCHIVO ORIGINAL DE LA VERSIÓN " + header.GameVersion + " CONSERVADO EN LA "
                    + SlotLabel(OriginSlot) + " ANTES DE LA PRIMERA REESCRITURA");
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
            {
                game.Log.Priority(LogChannel.System, Callsign, "ARCHIVO ORIGINAL DE LA VERSIÓN " + header.GameVersion + " NO CONSERVADO: " + ex.Message.ToUpperInvariant());
            }
        }
    }
}
