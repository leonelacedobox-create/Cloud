using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat.Alerts;
using Retaguardia.Combat.Endurance;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int AlDays = 4;

        /// <summary>Minutos que tarda el operador en atender la banda.</summary>
        private const int AlReaction = 6;

        /// <summary>Seguimiento de una columna del escenario de alertas.</summary>
        private sealed class AlertLedger
        {
            public readonly bool Operator;
            public readonly AlertBoardModel Board = new AlertBoardModel();
            public readonly PerimeterModel Front = new PerimeterModel();
            public readonly Dictionary<string, long> ClosedAt = new Dictionary<string, long>();
            public int SeenNumber;
            public int SeenClosed;
            public int PendingSince = -1;
            public int AckOrders, Presses, Sent;
            public int Cues, SignalMinutes;
            public long LastSignals = -1;
            public int BannerChecks, BannerOk;
            public int Refreshes, ReadOnlyBreaks;
            public int EarlyEndurance;
            public int Reopened;
            public EnduranceLevel Worst = EnduranceLevel.Sustained;
            public int DryMinutes;
            public string FirstBanner = string.Empty;
            public string FirstFlash = string.Empty;
            public string FirstRow = string.Empty;

            public AlertLedger(bool op)
            {
                Operator = op;
            }
        }

        /// <summary>
        /// 0.0.53: alertas críticas en flujo real. Tres campañas de 4 días con la misma semilla, la amenaza
        /// natural y ZI en explotación intensiva; convoyes simulados reponen todos los puestos menos la
        /// munición de ZI. En SIN ACUSE nadie atiende la banda: las alertas se elevan y la de munición
        /// agotándose se repite. En OPERADOR un oficial mira la banda cada minuto y, a los 6 minutos de ver una
        /// alerta pendiente, acusa recibo de todas y, si alguna es de tiempo de combate, pulsa los convoyes
        /// urgentes del monitor; su gemela se guarda y se carga con alertas abiertas. Comprueba el servicio
        /// del oficial de guardia, el asentamiento, la elevación y la repetición sin acuse, el acuse medio, la
        /// respuesta logística, la permanencia antes de cerrar, la banda, las señales sonoras, los partes, la
        /// gemela y el coste.
        /// </summary>
        private static void Alerts(Report report, ulong seed)
        {
            GameManager control = Program.CreateGame(seed);
            GameManager op = Program.CreateGame(seed);
            GameManager twin = Program.CreateGame(seed);
            foreach (GameManager g in new[] { control, op, twin })
            {
                g.Start();
                g.Step(1);
            }

            var ledgers = new Dictionary<GameManager, AlertLedger> { [control] = new AlertLedger(false), [op] = new AlertLedger(true), [twin] = new AlertLedger(true) };
            int tps = op.Config.TicksPerSecond;
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;
            for (int minute = 1; minute <= AlDays * 1440; minute++)
            {
                foreach (GameManager g in new[] { control, op, twin })
                {
                    EnduranceActionsOf(g, minute, false);
                    if (g != control && minute % EnRefillMinutes == 0) BaseAmmo(g);
                }

                foreach (GameManager g in new[] { op, twin }) AlertOperator(g, minute, ledgers[g]);
                foreach (GameManager g in new[] { control, op, twin }) g.Step(tps);
                foreach (GameManager g in new[] { control, op, twin }) ObserveAlerts(g, minute, ledgers[g]);

                // Gemela del operador guardada y cargada con alertas abiertas, pasado el primer día.
                FrontAlertState ts = twin.Context.Services.Get<FrontAlertState>();
                if (!reloaded && minute > 1440 && ts.Alerts.Count > 0)
                {
                    reloaded = true;
                    reloadMinute = minute;
                    reloadState = ts.Alerts.Count + " ABIERTAS · " + string.Join(", ", ts.Alerts.Select(a => FrontAlertState.Prosign(a.Precedence) + " " + a.Number + " " + a.Title
                        + (a.Acknowledged ? " ACUSADA" : " SIN ACUSE") + (a.EaseSince >= 0 ? " REMITIENDO" : string.Empty)));
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                    bool sameHash = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    reloadMatches = loaded && sameHash;
                    if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA");
                    AlertLedger lt = ledgers[twin];
                    ledgers.Remove(twin);
                    twin.Dispose();
                    twin = load.Game;
                    ledgers[twin] = lt;
                }
            }

            bool twinSame = reloaded && twin.ComputeStateHash() == op.ComputeStateHash();
            AlertLedger lc = ledgers[control], lo = ledgers[op];
            FrontAlertState sc = control.Context.Services.Get<FrontAlertState>(), so = op.Context.Services.Get<FrontAlertState>();
            EnduranceState ec = control.Context.Services.Get<EnduranceState>();
            foreach (var row in new[] { ("SIN ACUSE", control, sc, lc), ("OPERADOR", op, so, lo) })
            {
                FrontAlertState s = row.Item3;
                AlertLedger l = row.Item4;
                Line(row.Item1 + ": " + s.TotalRaised + " ALERTAS (Z " + s.RaisedBy(Precedence.Flash) + ", O " + s.RaisedBy(Precedence.Immediate) + ", P " + s.RaisedBy(Precedence.Priority)
                     + ") · " + s.TotalWorsened + " AGRAVADAS · " + s.TotalEscalated + " ELEVADAS · " + s.TotalRepeats + " REPETICIONES · " + s.TotalAcknowledged + " ACUSES"
                     + (s.TotalAcknowledged > 0 ? " (MEDIO " + s.MeanAck.ToString("0.0", CultureInfo.InvariantCulture) + " MIN, PEOR " + s.WorstAck + " MIN)" : string.Empty)
                     + " · " + s.TotalClosed + " CERRADAS (ABIERTAS DE MEDIA " + (s.TotalClosed > 0 ? ((double)s.OpenMinutes / s.TotalClosed).ToString("0", CultureInfo.InvariantCulture) : "0")
                     + " MIN) · " + s.Alerts.Count + " ABIERTAS AL FINAL · " + l.Cues + " SEÑALES SONORAS EN " + l.SignalMinutes + " MINUTOS CON SEÑAL · REABIERTAS EN LA PERMANENCIA " + l.Reopened);
                Line("   ZI PEOR NIVEL " + ec.Label(l.Worst) + " · " + l.DryMinutes + " MIN-ESCUADRA SIN MUNICIÓN" + (l.Operator ? " · " + l.AckOrders + " ACUSES DEL OPERADOR · "
                     + l.Presses + " PULSACIONES DE CONVOYES URGENTES · " + l.Sent + " CONVOYES" : string.Empty));
            }

            Line("PRIMERA BANDA (SIN ACUSE): " + lc.FirstBanner);
            Line("PRIMERA FILA DE LA COLA (SIN ACUSE): " + lc.FirstRow);
            Line("PRIMERA Z (SIN ACUSE): " + lc.FirstFlash);
            LogEntry daily = control.Log.FindLatestContaining("PARTE DIARIO DE ALERTAS");
            Line("PARTE DIARIO (SIN ACUSE): " + (daily.IsValid ? daily.Message : "SIN PARTE"));
            LogEntry dailyOp = op.Log.FindLatestContaining("PARTE DIARIO DE ALERTAS");
            Line("PARTE DIARIO (OPERADOR): " + (dailyOp.IsValid ? dailyOp.Message : "SIN PARTE"));
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);

            bool duty = new[] { control, op }.All(g => g.Log.FindLatestContaining("OFICIAL DE GUARDIA EN SERVICIO").IsValid);
            bool ziFlash = sc.History.Any(h => h.Sector == "ZI" && h.Kind == AlertKind.Endurance && h.Peak == Precedence.Flash)
                           || sc.Alerts.Any(a => a.Front.Sector.Id == EnSector && a.Kind == AlertKind.Endurance && a.Peak == Precedence.Flash);
            int repeatLogs = Count(control, "REPETICIÓN ALERTA ");
            int raisedLogs = Count(control, " SIN ACUSE DE RECIBO EN ");
            int dailies = Count(control, "PARTE DIARIO DE ALERTAS");
            int flashLogs = 0;
            for (int i = 0; i < control.Log.Count; i++)
            {
                LogEntry e = control.Log[i];
                if (e.Precedence == Precedence.Flash && e.Origin == FrontAlertState.Callsign) flashLogs++;
            }

            report.Check("GUARDIA: el oficial de guardia entra en servicio con el enlace y no da alertas de tiempo de combate durante su asentamiento", duty && lc.EarlyEndurance == 0 && lo.EarlyEndurance == 0);
            report.Check("SIN ACUSE: ZI llega a MUNICIÓN AGOTÁNDOSE (Z), la alerta se repite sin acuse y las alertas O y P se elevan en su plazo, con su parte FLASH",
                ziFlash && sc.TotalRepeats > 0 && repeatLogs == sc.TotalRepeats && sc.TotalEscalated > 0 && raisedLogs == sc.TotalEscalated && sc.TotalAcknowledged == 0 && flashLogs > 0);
            report.Check("OPERADOR: acusa cada alerta en menos de 10 minutos de media y ninguna se eleva ni se repite",
                so.TotalAcknowledged > 0 && so.MeanAck <= 10 && so.TotalEscalated == 0 && so.TotalRepeats == 0);
            report.Check("OPERADOR: las alertas de tiempo de combate disparan convoyes urgentes; ZI no llega a AGOTÁNDOSE y pasa menos tiempo sin munición",
                lo.Sent > 0 && lo.Worst < EnduranceLevel.Exhausted && lo.DryMinutes < lc.DryMinutes);
            report.Check("PERMANENCIA: las alertas se cierran tras su permanencia y casi ninguna se reabre dentro de ella (<= 10 % de los cierres)",
                sc.TotalClosed > 0 && so.TotalClosed > 0 && lc.Reopened * 10 <= sc.TotalClosed && lo.Reopened * 10 <= so.TotalClosed);
            report.Check("BANDA: muestra siempre la alerta más grave sin acuse; una señal sonora por minuto con señal nueva, ninguna perdida; el tablero solo lee",
                lc.BannerChecks > 0 && lc.BannerOk == lc.BannerChecks && lo.BannerOk == lo.BannerChecks && lc.Cues == lc.SignalMinutes && lo.Cues == lo.SignalMinutes
                && lc.Refreshes > 0 && lc.ReadOnlyBreaks == 0 && lo.ReadOnlyBreaks == 0);
            report.Check("PARTES: parte diario de alertas a las 0600 y cláusula de alertas en el parte de situación",
                dailies >= AlDays - 1 && daily.IsValid && daily.Message.Contains(" EN 24 H") && control.Context.Services.Get<PerimeterState>().LastSitrep.Contains("ALERTAS: "));
            report.Check("ALERTAS: gemela guardada con alertas abiertas, idéntica hasta el final", reloadMatches && twinSame);

            const int measured = 3000;
            var watchBoard = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 50; i++)
            {
                var b = new AlertBoardModel();
                b.Refresh(control);
            }

            watchBoard.Stop();
            double msBoard = watchBoard.Elapsed.TotalMilliseconds / 50;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            control.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON ALERTAS ABIERTAS: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture)
                 + " B/CICLO · REFRESCO DEL TABLERO " + msBoard.ToString("0.000", CultureInfo.InvariantCulture) + " MS");
            report.Check("ALERTAS: coste estable (< 45 µs y < 128 B por ciclo; refresco del tablero < 1 ms)", usPerTick < 45 && bytesPerTick < 128 && msBoard < 1);
            control.Dispose();
            op.Dispose();
            twin.Dispose();
        }

        /// <summary>
        /// El operador mira la banda: a los <see cref="AlReaction"/> minutos de ver una alerta pendiente acusa
        /// recibo de todas y, si hay alguna de tiempo de combate, pulsa los convoyes urgentes del monitor.
        /// </summary>
        private static void AlertOperator(GameManager g, int minute, AlertLedger l)
        {
            AlertBoardModel b = l.Board;
            b.Refresh(g);
            if (b.Pending == 0)
            {
                l.PendingSince = -1;
                return;
            }

            if (l.PendingSince < 0) l.PendingSince = minute;
            if (minute - l.PendingSince < AlReaction) return;
            l.PendingSince = -1;
            bool endurance = b.Rows.Any(r => !r.Acknowledged && r.Kind == AlertKind.Endurance);
            if (AlertBoardModel.AcknowledgeAll(g) != null) l.AckOrders++;
            if (!endurance) return;
            l.Front.Refresh(g);
            if (l.Front.Monitor.RoadDue == 0) return;
            l.Presses++;
            l.Sent += FrontMonitorPanel.ResupplyAlerted(g, l.Front.Monitor);
        }

        private static void ObserveAlerts(GameManager g, int minute, AlertLedger l)
        {
            FrontAlertState s = g.Context.Services.Get<FrontAlertState>();
            AlertBoardModel b = l.Board;
            if (minute % 60 == 0)
            {
                ulong before = g.ComputeStateHash();
                b.Refresh(g);
                l.Refreshes++;
                if (g.ComputeStateHash() != before) l.ReadOnlyBreaks++;
            }
            else
            {
                b.Refresh(g);
            }

            AlertCue cue;
            if (b.TryTakeCue(out cue)) l.Cues++;
            if (l.LastSignals >= 0 && s.Signals > l.LastSignals) l.SignalMinutes++;
            l.LastSignals = s.Signals;

            // Banda: la alerta de la banda es la más grave sin acuse (a igualdad, la más antigua).
            FrontAlert top = s.Alerts.Where(a => !a.Acknowledged).OrderByDescending(a => a.Precedence).ThenBy(a => a.Number).FirstOrDefault();
            if (top != null)
            {
                l.BannerChecks++;
                if (b.BannerVisible && b.BannerNumber == top.Number && b.BannerPrecedence == top.Precedence) l.BannerOk++;
                if (l.FirstBanner.Length == 0)
                {
                    l.FirstBanner = b.BannerText;
                    AlertRow r = b.Rows.FirstOrDefault();
                    if (r != null) l.FirstRow = r.Text;
                }
            }

            // Cierres y aperturas: una alerta de la misma magnitud y sector que se reabre dentro de la permanencia.
            while (l.SeenClosed < s.TotalClosed && s.History.Count > 0)
            {
                int k = Math.Min(s.History.Count, s.TotalClosed - l.SeenClosed) - 1;
                for (int i = k; i >= 0; i--)
                {
                    AlertRecord h = s.History[i];
                    l.ClosedAt[h.Sector + "/" + h.Kind] = h.ClosedAt;
                }

                l.SeenClosed = s.TotalClosed;
            }

            foreach (FrontAlert a in s.Alerts)
            {
                if (a.Number <= l.SeenNumber) continue;
                long closed;
                if (l.ClosedAt.TryGetValue(a.Front.Callsign + "/" + a.Kind, out closed) && a.RaisedAt - closed < a.Rule.HoldMinutes) l.Reopened++;
                if (a.Kind == AlertKind.Endurance && minute <= EnduranceState.SettleMinutes + 2) l.EarlyEndurance++;
            }

            foreach (FrontAlert a in s.Alerts)
            {
                if (a.Number > l.SeenNumber) l.SeenNumber = a.Number;
                if (a.Precedence == Precedence.Flash && l.FirstFlash.Length == 0)
                {
                    LogEntry e = g.Log.FindLatestContaining("ALERTA " + a.Number);
                    if (e.IsValid && e.Precedence == Precedence.Flash) l.FirstFlash = e.Message;
                }
            }

            EnduranceState en = g.Context.Services.Get<EnduranceState>();
            SectorEndurance zi = en.Active ? en.Find(EnSector) : null;
            if (zi != null && zi.Tracked && minute > EnduranceState.SettleMinutes && zi.Level > l.Worst) l.Worst = zi.Level;
            PerimeterState perimeter = g.Context.Services.Get<PerimeterState>();
            FrontSector f = perimeter.Active ? perimeter.Find(EnSector) : null;
            if (f == null) return;
            foreach (Squad q in f.Squads) if (q.Status == SquadStatus.Posted && q.Ammo == AmmoStatus.Dry) l.DryMinutes++;
        }
    }
}
