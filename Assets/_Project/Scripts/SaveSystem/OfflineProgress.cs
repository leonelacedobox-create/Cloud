using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Numerics;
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

        public bool Capped { get; internal set; }

        public bool Interrupted { get; internal set; }

        public string FromTime { get; internal set; }

        public string ToTime { get; internal set; }

        public IReadOnlyList<KeyValuePair<string, double>> Changes { get; internal set; } = Array.Empty<KeyValuePair<string, double>>();

        public string Summary { get; internal set; } = string.Empty;

        public bool Applied => Ticks > 0;
    }

    /// <summary>
    /// Progreso fuera de línea: el tiempo real transcurrido desde el último guardado se simula
    /// a cadencia x1 con el mismo motor determinista (sin aproximaciones), hasta el límite
    /// configurado. Durante la recuperación solo los partes INMEDIATO y FLASH llegan a los
    /// destinos; el resto queda en el historial de radio.
    /// </summary>
    public static class OfflineProgress
    {
        public const string Callsign = "CENTRO DE OPERACIONES";

        public static OfflineReport Run(GameManager game, double elapsedRealSeconds, SaveOptions options)
        {
            if (game == null) throw new ArgumentNullException(nameof(game));
            if (options == null) throw new ArgumentNullException(nameof(options));
            var report = new OfflineReport { ElapsedRealSeconds = Math.Max(0, SafeNumber.Sanitize(elapsedRealSeconds)) };
            if (game.State != GameState.Running || report.ElapsedRealSeconds < options.OfflineMinimumSeconds)
            {
                return report;
            }

            double capSeconds = options.OfflineCapHours * 3600.0;
            double seconds = Math.Min(report.ElapsedRealSeconds, capSeconds);
            report.Capped = report.ElapsedRealSeconds > capSeconds;
            long ticks = (long)Math.Floor(seconds * game.Config.TicksPerSecond);
            report.FromTime = game.CurrentTime.ToString();

            EconomyState economy;
            double[] before = null;
            if (game.Context.Services.TryGet(out economy))
            {
                before = new double[economy.Catalog.Count];
                for (int i = 0; i < before.Length; i++) before[i] = economy.Base.Get(new ItemId(i));
            }

            Precedence previous = game.Log.SinkThreshold;
            game.Log.SinkThreshold = Precedence.Immediate;
            long done = 0;
            try
            {
                long chunk = Math.Max(1, options.OfflineChunkTicks);
                while (done < ticks && game.State == GameState.Running)
                {
                    long n = Math.Min(chunk, ticks - done);
                    game.Step(n);
                    done += n;
                }
            }
            finally
            {
                game.Log.SinkThreshold = previous;
            }

            report.Ticks = done;
            report.Interrupted = done < ticks;
            report.SimulatedSeconds = done / (double)game.Config.TicksPerSecond;
            report.ToTime = game.CurrentTime.ToString();

            var changes = new List<KeyValuePair<string, double>>();
            if (before != null)
            {
                foreach (ItemId item in economy.Catalog.DisplayOrder)
                {
                    double delta = economy.Base.Get(item) - before[item.Index];
                    if (Math.Abs(delta) >= 0.005)
                    {
                        changes.Add(new KeyValuePair<string, double>(economy.Catalog[item].Abbreviation, delta));
                    }
                }
            }

            report.Changes = changes;
            report.Summary = BuildSummary(report, options);
            if (game.State == GameState.Running)
            {
                game.Log.Priority(LogChannel.Command, Callsign, report.Summary);
            }

            return report;
        }

        public static string BuildSummary(OfflineReport report, SaveOptions options)
        {
            var sb = new StringBuilder();
            sb.Append("PARTE DE AUSENCIA: ").Append(NumberFormatter.FormatDuration(report.ElapsedRealSeconds)).Append(" FUERA DE LÍNEA. ");
            sb.Append("CAMPAÑA AVANZA DE ").Append(report.FromTime).Append(" A ").Append(report.ToTime);
            if (report.Capped)
            {
                sb.Append(". LÍMITE DE ").Append(options.OfflineCapHours.ToString("0.#", CultureInfo.InvariantCulture))
                  .Append("H: ").Append(NumberFormatter.FormatDuration(report.ElapsedRealSeconds - report.SimulatedSeconds)).Append(" NO COMPUTADAS");
            }

            if (report.Interrupted)
            {
                sb.Append(". RECUPERACIÓN INTERRUMPIDA POR FALLA");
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
