using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.SaveSystem
{
    /// <summary>Resultado de la recuperación de tiempo fuera de línea.</summary>
    public sealed class OfflineReport
    {
        public double ElapsedRealSeconds { get; internal set; }

        public double SimulatedSeconds { get; internal set; }

        public long Ticks { get; internal set; }

        /// <summary>Ciclos que tocaba computar (ausencia hasta el límite) antes de un alto (0.0.92).</summary>
        public long PlannedTicks { get; internal set; }

        public bool Capped { get; internal set; }

        public bool Interrupted { get; internal set; }

        /// <summary>Régimen de ausencia aplicado (0.0.92): «full», «none» o el identificador de la regla de alto.</summary>
        public string Regime { get; internal set; } = OfflineProgress.Full;

        /// <summary>Nombre del régimen: CÓMPUTO COMPLETO, SIN CÓMPUTO o el de la regla de alto.</summary>
        public string RegimeName { get; internal set; } = OfflineProgress.FullName;

        /// <summary>El cómputo se detuvo por la regla de alto (0.0.92).</summary>
        public bool Halted { get; internal set; }

        /// <summary>Texto del alto («CAÍDA DE SECTOR») y hora de campaña en que se detuvo el cómputo.</summary>
        public string HaltText { get; internal set; } = string.Empty;

        public string HaltedAt { get; internal set; } = string.Empty;

        /// <summary>Campaña archivada en pausa por el mando: la ausencia no se computa (0.0.92).</summary>
        public bool ArchivedPaused { get; internal set; }

        /// <summary>Régimen SIN CÓMPUTO: la campaña espera al mando (0.0.92).</summary>
        public bool Disabled { get; internal set; }

        public string FromTime { get; internal set; }

        public string ToTime { get; internal set; }

        public IReadOnlyList<KeyValuePair<string, double>> Changes { get; internal set; } = Array.Empty<KeyValuePair<string, double>>();

        /// <summary>Secciones del parte de ausencia con sus renglones (0.0.92).</summary>
        public IReadOnlyList<AbsenceSection> Sections { get; internal set; } = Array.Empty<AbsenceSection>();

        /// <summary>Renglones del resumen de radio, en el orden del catálogo (0.0.92).</summary>
        public IReadOnlyList<AbsenceRow> SummaryRows { get; internal set; } = Array.Empty<AbsenceRow>();

        /// <summary>Partes INMEDIATO y FLASH emitidos durante la ausencia, en orden (0.0.92).</summary>
        public IReadOnlyList<AbsenceDispatch> Dispatches { get; internal set; } = Array.Empty<AbsenceDispatch>();

        public long DispatchesDropped { get; internal set; }

        /// <summary>Partes emitidos durante la ausencia por precedencia (0.0.92).</summary>
        public long FlashPosts { get; internal set; }

        public long ImmediatePosts { get; internal set; }

        public long PriorityPosts { get; internal set; }

        public long RoutinePosts { get; internal set; }

        public string Summary { get; internal set; } = string.Empty;

        /// <summary>Tiempo fuera de línea que no se computó: el del límite y, con alto, el que quedaba tras él.</summary>
        public double NotComputedSeconds => Math.Max(0, ElapsedRealSeconds - SimulatedSeconds);

        public bool Applied => Ticks > 0;

        /// <summary>Hay parte que dar al mando: se computó la ausencia o se explica por qué no (pausa, régimen).</summary>
        public bool Reported => Summary.Length > 0;

        /// <summary>Renglón del parte por identificador del catálogo (el primero, si se abre por sector o calibre).</summary>
        public AbsenceRow Row(string id)
        {
            for (int s = 0; s < Sections.Count; s++)
            {
                IReadOnlyList<AbsenceRow> rows = Sections[s].Rows;
                for (int i = 0; i < rows.Count; i++)
                    if (rows[i].Definition.Id == id) return rows[i];
            }

            return null;
        }

        /// <summary>Renglón del parte por indicador leído («fired:cal.9mm», «integrity:sec.pn»).</summary>
        public AbsenceRow RowOf(string gauge)
        {
            for (int s = 0; s < Sections.Count; s++)
            {
                IReadOnlyList<AbsenceRow> rows = Sections[s].Rows;
                for (int i = 0; i < rows.Count; i++)
                    if (rows[i].Gauge == gauge) return rows[i];
            }

            return null;
        }
    }

    /// <summary>
    /// Recuperación por tramos del tiempo fuera de línea (0.0.92): el tiempo real transcurrido desde el último archivo se
    /// simula a cadencia x1 con el mismo motor determinista, minuto de campaña a minuto, hasta el límite o hasta la regla de
    /// alto del régimen de ausencia. El anfitrión la avanza en cada cuadro con un presupuesto de tiempo real y muestra el
    /// avance; las pruebas y el servicio sin anfitrión la llevan de una vez con <see cref="OfflineProgress.Run"/>. Durante
    /// la recuperación solo los partes INMEDIATO y FLASH llegan a los destinos; el resto queda en el historial de radio.
    /// </summary>
    public sealed class OfflineCatchUp
    {
        private readonly GameManager _game;
        private readonly SaveOptions _options;
        private readonly OfflineReport _report;
        private readonly OfflineLedger _ledger;
        private readonly AbsenceDefinition _halt;
        private readonly long _step;
        private EconomyState _economy;
        private double[] _stockBefore;
        private Precedence _previousThreshold;
        private double _haltBase;
        private bool _running;
        private bool _closed;
        private long _done;

        public OfflineCatchUp(GameManager game, double elapsedRealSeconds, SaveOptions options, bool archivedPaused = false)
        {
            _game = Guard.NotNull(game, nameof(game));
            _options = Guard.NotNull(options, nameof(options));
            _report = new OfflineReport { ElapsedRealSeconds = Math.Max(0, SafeNumber.Sanitize(elapsedRealSeconds)) };
            _step = Math.Max(1, game.Config.TicksPerSecond);
            string regime = string.IsNullOrEmpty(options.OfflineRegime) ? OfflineProgress.Full : options.OfflineRegime;
            GameCatalog catalog;
            game.Context.Services.TryGet(out catalog);
            if (regime == OfflineProgress.None)
            {
                _report.Regime = regime;
                _report.RegimeName = OfflineProgress.NoneName;
            }
            else if (regime != OfflineProgress.Full)
            {
                _halt = catalog != null && catalog.Absence != null ? catalog.Absence.Halt(regime) : null;
                if (_halt != null)
                {
                    _report.Regime = _halt.Id;
                    _report.RegimeName = _halt.Name;
                }
            }

            _report.FromTime = game.CurrentTime.ToString();
            _report.ToTime = _report.FromTime;
            if (game.State != GameState.Running || _report.ElapsedRealSeconds < options.OfflineMinimumSeconds) return;

            if (archivedPaused && options.OfflineRespectPause)
            {
                _report.ArchivedPaused = true;
                return;
            }

            if (regime == OfflineProgress.None)
            {
                _report.Disabled = true;
                return;
            }

            double capSeconds = options.OfflineCapHours * 3600.0;
            double seconds = Math.Min(_report.ElapsedRealSeconds, capSeconds);
            _report.Capped = _report.ElapsedRealSeconds > capSeconds;
            _report.PlannedTicks = Math.Max(0, (long)Math.Floor(seconds * game.Config.TicksPerSecond));
            if (_report.PlannedTicks == 0) return;

            _ledger = new OfflineLedger(game);
            if (game.Context.Services.TryGet(out _economy))
            {
                _stockBefore = new double[_economy.Catalog.Count];
                for (int i = 0; i < _stockBefore.Length; i++) _stockBefore[i] = _economy.Base.Get(new ItemId(i));
            }

            _ledger.Begin();
            if (_halt != null) _haltBase = game.Context.Gauges.Read(_halt.Gauge);
            _previousThreshold = game.Log.SinkThreshold;
            game.Log.SinkThreshold = Precedence.Immediate;
            _running = true;
        }

        public OfflineReport Report => _report;

        /// <summary>Ciclos por computar (hasta el límite) y computados.</summary>
        public long TotalTicks => _report.PlannedTicks;

        public long DoneTicks => _done;

        /// <summary>Tiempo de campaña por computar y computado, en segundos de simulación (minutos de campaña).</summary>
        public double TotalSeconds => TotalTicks / (double)_game.Config.TicksPerSecond;

        public double DoneSeconds => _done / (double)_game.Config.TicksPerSecond;

        /// <summary>Fracción computada, de 0 a 1.</summary>
        public double Progress => TotalTicks > 0 ? Math.Min(1, _done / (double)TotalTicks) : 1;

        /// <summary>No queda nada que simular: cómputo completo, alto, falla o nada que computar.</summary>
        public bool Done => !_running || _done >= TotalTicks || _report.Halted || _game.State != GameState.Running;

        public bool Closed => _closed;

        public CampaignTime CurrentTime => _game.CurrentTime;

        /// <summary>
        /// Avanza a lo sumo <paramref name="maxTicks"/> ciclos, minuto de campaña a minuto, comprobando tras cada minuto los
        /// mínimos del parte y la regla de alto. Devuelve true si la recuperación ya no tiene nada que simular.
        /// </summary>
        public bool Advance(long maxTicks)
        {
            if (Done) return true;
            long budget = Math.Max(1, maxTicks);
            while (budget > 0 && _done < TotalTicks && _game.State == GameState.Running)
            {
                // Tramos alineados al minuto de campaña: el alto y los mínimos se leen en el mismo ciclo sea cual sea el
                // presupuesto del cuadro.
                long n = Math.Min(Math.Min(_step - _done % _step, TotalTicks - _done), budget);
                long stepped = _game.Step(n);
                _done += stepped;
                budget -= n;
                if (stepped < n) break;
                if (_done % _step != 0 && _done < TotalTicks) continue;
                _ledger.Sample();
                if (_halt != null && _game.Context.Gauges.Read(_halt.Gauge) > _haltBase + 1e-9)
                {
                    _report.Halted = true;
                    _report.HaltText = _halt.Message;
                    _report.HaltedAt = _game.CurrentTime.ToString();
                    break;
                }
            }

            return Done;
        }

        /// <summary>Cierra la recuperación: restablece la radio, cierra el libro y da el parte de ausencia. Idempotente.</summary>
        public OfflineReport Finish()
        {
            if (_closed) return _report;
            _closed = true;
            if (_running)
            {
                _game.Log.SinkThreshold = _previousThreshold;
                _ledger.End();
                _report.Ticks = _done;
                _report.Interrupted = _done < TotalTicks && !_report.Halted;
                _report.SimulatedSeconds = _done / (double)_game.Config.TicksPerSecond;
                _report.ToTime = _game.CurrentTime.ToString();
                _report.Sections = _ledger.Sections;
                _report.SummaryRows = new List<AbsenceRow>(_ledger.SummaryRows());
                _report.Dispatches = _ledger.Dispatches;
                _report.DispatchesDropped = _ledger.DispatchesDropped;
                _report.FlashPosts = _ledger.PostedWith(Precedence.Flash);
                _report.ImmediatePosts = _ledger.PostedWith(Precedence.Immediate);
                _report.PriorityPosts = _ledger.PostedWith(Precedence.Priority);
                _report.RoutinePosts = _ledger.PostedWith(Precedence.Routine);
                _report.Changes = StockChanges();
                _running = false;
            }

            _report.Summary = OfflineProgress.BuildSummary(_report, _options, _ledger);
            if (_game.State == GameState.Running && _report.Summary.Length > 0)
            {
                if (_report.Halted)
                {
                    _game.SetSpeed(SimSpeed.Paused);
                    _game.Log.Immediate(LogChannel.Command, OfflineProgress.Callsign, _report.Summary);
                }
                else
                {
                    _game.Log.Priority(LogChannel.Command, OfflineProgress.Callsign, _report.Summary);
                }
            }

            return _report;
        }

        private IReadOnlyList<KeyValuePair<string, double>> StockChanges()
        {
            var changes = new List<KeyValuePair<string, double>>();
            if (_stockBefore == null) return changes;
            foreach (ItemId item in _economy.Catalog.DisplayOrder)
            {
                double delta = _economy.Base.Get(item) - _stockBefore[item.Index];
                if (Math.Abs(delta) >= 0.005) changes.Add(new KeyValuePair<string, double>(_economy.Catalog[item].Abbreviation, delta));
            }

            return changes;
        }
    }

    /// <summary>Progreso fuera de línea de una vez (pruebas, servicio sin anfitrión) y texto del parte de ausencia.</summary>
    public static class OfflineProgress
    {
        public const string Callsign = "CENTRO DE OPERACIONES";

        /// <summary>Régimen de cómputo completo hasta el límite.</summary>
        public const string Full = "full";

        /// <summary>Régimen sin cómputo: la campaña espera al mando.</summary>
        public const string None = "none";

        public const string FullName = "CÓMPUTO COMPLETO";

        public const string NoneName = "SIN CÓMPUTO";

        /// <summary>Partes INMEDIATO y FLASH que el parte conserva por escrito; el resto queda en el historial de radio.</summary>
        public const int MaxDispatches = 200;

        public static OfflineReport Run(GameManager game, double elapsedRealSeconds, SaveOptions options, bool archivedPaused = false)
        {
            var catchUp = new OfflineCatchUp(game, elapsedRealSeconds, options, archivedPaused);
            long chunk = Math.Max(1, options.OfflineChunkTicks);
            while (!catchUp.Advance(chunk))
            {
            }

            return catchUp.Finish();
        }

        public static string BuildSummary(OfflineReport report, SaveOptions options) => BuildSummary(report, options, null);

        internal static string BuildSummary(OfflineReport report, SaveOptions options, OfflineLedger ledger)
        {
            if (report.ElapsedRealSeconds < options.OfflineMinimumSeconds) return string.Empty;
            var sb = new StringBuilder();
            sb.Append("PARTE DE AUSENCIA: ").Append(NumberFormatter.FormatDuration(report.ElapsedRealSeconds)).Append(" FUERA DE LÍNEA. ");
            if (report.ArchivedPaused)
            {
                return sb.Append("CAMPAÑA ARCHIVADA EN PAUSA POR EL MANDO: SIN CÓMPUTO DE AUSENCIA. LA CAMPAÑA SIGUE EN ").Append(report.FromTime).ToString();
            }

            if (report.Disabled)
            {
                return sb.Append("RÉGIMEN SIN CÓMPUTO: LA CAMPAÑA ESPERA AL MANDO EN ").Append(report.FromTime).ToString();
            }

            if (!report.Applied && !report.Interrupted) return string.Empty;
            sb.Append("CAMPAÑA AVANZA DE ").Append(report.FromTime).Append(" A ").Append(report.ToTime);
            if (report.Halted)
            {
                double remaining = Math.Max(0, Math.Min(report.ElapsedRealSeconds, options.OfflineCapHours * 3600.0) - report.SimulatedSeconds);
                sb.Append(". ").Append(report.RegimeName).Append(": ").Append(report.HaltText).Append(" A LAS ").Append(report.HaltedAt).Append(". ")
                  .Append(NumberFormatter.FormatDuration(remaining)).Append(" NO COMPUTADAS; CAMPAÑA EN PAUSA A LA ESPERA DEL MANDO");
            }

            if (report.Capped)
            {
                sb.Append(". LÍMITE DE ").Append(options.OfflineCapHours.ToString("0.#", CultureInfo.InvariantCulture))
                  .Append("H: ").Append(NumberFormatter.FormatDuration(report.ElapsedRealSeconds - Math.Min(report.ElapsedRealSeconds, options.OfflineCapHours * 3600.0)))
                  .Append(" NO COMPUTADAS");
            }

            if (report.Interrupted)
            {
                sb.Append(". RECUPERACIÓN INTERRUMPIDA POR FALLA");
            }

            if (ledger != null)
            {
                int n = 0;
                foreach (AbsenceRow row in ledger.SummaryRows())
                {
                    sb.Append(n == 0 ? ". " : " · ").Append(row.Brief);
                    n++;
                }

                if (report.FlashPosts + report.ImmediatePosts > 0)
                {
                    sb.Append(". PARTES EN RED: ").Append(report.FlashPosts).Append(" FLASH, ").Append(report.ImmediatePosts).Append(report.ImmediatePosts == 1 ? " INMEDIATO" : " INMEDIATOS");
                }
            }

            sb.Append(". BALANCE DE EXISTENCIAS: ");
            if (report.Changes.Count == 0)
            {
                sb.Append("SIN VARIACIÓN");
            }
            else
            {
                for (int i = 0; i < report.Changes.Count; i++)
                {
                    if (i > 0) sb.Append(", ");
                    double d = report.Changes[i].Value;
                    sb.Append(report.Changes[i].Key).Append(' ').Append(d >= 0 ? "+" : "-").Append(NumberFormatter.Format(Math.Abs(d)));
                }
            }

            return sb.ToString();
        }
    }
}
