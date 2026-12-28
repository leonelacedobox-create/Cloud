using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int SsDays = 11;
        private const int SsCutFrom = 2 * 1440;
        private const int SsRefillMinutes = 360;
        private const string SsCutSector = "sec.industrial_zone";

        /// <summary>Seguimiento del estado de los sectores de una columna.</summary>
        private sealed class StatusLedger
        {
            public int AmberAt = -1, RedAt = -1, FallAt = -1;
            public int NeighbourContactsAtFall, NeighbourContactsEnd;
            public int OwnContactsAtFall;
            public double MinControl = SectorIntegrityState.FullControl;
            public double MinIndex = 1;
            public string LinkText = string.Empty;
            public string AmberText = string.Empty, RedText = string.Empty, FallText = string.Empty, BreachText = string.Empty;
            public Precedence RedPrecedence, FallPrecedence;
            public readonly List<string> Falls = new List<string>();
        }

        /// <summary>
        /// 0.0.46: integridad y estado de sector en flujo real. Tres campañas de once días con la misma
        /// semilla y amenaza natural, puestos con su sostenimiento y convoyes simulados que cada 6 h dejan
        /// cada línea a 3 días de su gasto. ABASTECIDA mantiene los convoyes; CORTE deja la Zona Industrial
        /// (ZI) sin ningún convoy desde el día 3: munición, raciones, combustible y material se agotan, el
        /// sector pasa de verde a ámbar y a rojo, las infiltraciones le quitan el control del interior y
        /// cae; la gemela sigue a CORTE y se guarda y carga con ZI caído. Comprueba el enlace, la
        /// histéresis y los partes de cambio de estado con su factor limitante, el control del interior en
        /// los partes de infiltración, la caída (repliegue bajo presión, armas de dotación abandonadas,
        /// posiciones arrasadas, depósito perdido), la presión sobre los vecinos, el rechazo de convoyes y
        /// guarnición al sector caído, el historial de 24 h, el panel ESTADO DEL SECTOR, el parte de
        /// situación, la gemela y el coste.
        /// </summary>
        private static void SectorStatus(Report report, ulong seed)
        {
            GameManager supplied = Program.CreateGame(seed);
            GameManager cut = Program.CreateGame(seed);
            GameManager twin = Program.CreateGame(seed);
            foreach (GameManager g in new[] { supplied, cut, twin })
            {
                g.Start();
                g.Step(1);
            }

            var ledgers = new Dictionary<GameManager, StatusLedger> { [supplied] = new StatusLedger(), [cut] = new StatusLedger() };
            int tps = cut.Config.TicksPerSecond;
            GameCatalog catalog = cut.Context.Services.Get<GameCatalog>();
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;
            string[] redPanel = null, fallPanel = null;
            bool redPanelSound = false, fallPanelSound = false;
            DispatchConvoyCommand convoy = null;
            FormSquadCommand form = null;
            for (int minute = 1; minute <= SsDays * 1440; minute++)
            {
                StatusActionsOf(supplied, minute, false);
                StatusActionsOf(cut, minute, true);
                StatusActionsOf(twin, minute, true);
                StatusLedger lc = ledgers[cut];
                if (lc.FallAt > 0 && minute == lc.FallAt + 1)
                {
                    convoy = new DispatchConvoyCommand(SsCutSector, new int[0], new (string Item, double Amount)[0]);
                    form = new FormSquadCommand(SsCutSector, "sqd.rifle");
                    cut.Enqueue(convoy);
                    cut.Enqueue(form);
                }

                foreach (GameManager g in new[] { supplied, cut, twin }) g.Step(tps);
                ObserveStatus(cut, minute, lc, supplied, ledgers[supplied]);
                ObserveStatus(supplied, minute, ledgers[supplied], null, null);

                // Panel con ZI en rojo y antes de caer.
                if (redPanel == null && lc.RedAt > 0 && lc.FallAt < 0 && minute >= lc.RedAt + 60)
                {
                    SectorStatusPanel p;
                    PerimeterSectorRow row;
                    PerimeterModel model = StatusModel(cut, out p, out row);
                    redPanel = PanelLines(model, p, row);
                    redPanelSound = p.Visible && p.Status == Data.Definitions.SectorStatus.Red && p.Alert && p.Factors.Count == 5 && p.Factors.Count(f => f.Limiting) == 1
                        && p.ThresholdText.StartsWith("VERDE DESDE 70 %", StringComparison.Ordinal) && p.ControlText.StartsWith("CONTROL DEL INTERIOR ", StringComparison.Ordinal)
                        && p.BreachText.StartsWith("CADA INFECTADO INFILTRADO: ", StringComparison.Ordinal) && p.HoursText.StartsWith("ÚLTIMAS 24 H: ", StringComparison.Ordinal)
                        && p.Hours[SectorIntegrityState.Window - 1] == (int)Data.Definitions.SectorStatus.Red && p.FallText.StartsWith("SI CAE: ", StringComparison.Ordinal)
                        && row.StatusLabel == "ROJO" && row.StatusLine.StartsWith("INTEGRIDAD ", StringComparison.Ordinal) && model.StatusSummary.Contains("1 ROJO") && model.Alert;
                }

                // Panel, gemela guardada y cargada dos horas después de la caída de ZI.
                if (!reloaded && lc.FallAt > 0 && minute == lc.FallAt + 120)
                {
                    SectorStatusPanel p;
                    PerimeterSectorRow row;
                    PerimeterModel model = StatusModel(cut, out p, out row);
                    int falls = cut.Context.Services.Get<SectorIntegrityState>().TotalFalls;
                    fallPanel = PanelLines(model, p, row);
                    fallPanelSound = p.Visible && p.Fallen && p.Alert && p.FallText.StartsWith("CAÍDO EL DÍA ", StringComparison.Ordinal) && p.ControlText == "CONTROL DEL INTERIOR PERDIDO"
                        && p.Factors.All(f => f.ValueText == "SIN MEDIDA: SECTOR CAÍDO") && p.HoursText.Contains(" H CAÍDO") && p.HoursText.Contains(" H ROJO")
                        && p.Hours[SectorIntegrityState.Window - 1] == (int)Data.Definitions.SectorStatus.Fallen && row.Fallen && row.StatusLabel == "CAÍDO"
                        && row.StatusLine.StartsWith("CAÍDO EL DÍA ", StringComparison.Ordinal) && row.FlankText.StartsWith("SECTOR CAÍDO: ", StringComparison.Ordinal)
                        && model.StatusSummary.Contains(falls + (falls == 1 ? " CAÍDO" : " CAÍDOS")) && p.TotalsText.Contains(falls + (falls == 1 ? " SECTOR CAÍDO" : " SECTORES CAÍDOS")) && model.Alert;

                    reloaded = true;
                    reloadMinute = minute;
                    SectorIntegrityState a = twin.Context.Services.Get<SectorIntegrityState>();
                    reloadState = a.SitrepClause();
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                    bool sameHash = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    SectorIntegrityState b = loaded ? load.Game.Context.Services.Get<SectorIntegrityState>() : null;
                    bool sameStatus = b != null && a.SitrepClause() == b.SitrepClause() && a.TotalFalls == b.TotalFalls && a.TotalBreaches == b.TotalBreaches
                        && a.Sectors.Select(s => s.Status + "/" + s.Control.ToString("R", CultureInfo.InvariantCulture) + "/" + string.Join(",", s.HoursByStatus()) + "/" + s.FallText)
                            .SequenceEqual(b.Sectors.Select(s => s.Status + "/" + s.Control.ToString("R", CultureInfo.InvariantCulture) + "/" + string.Join(",", s.HoursByStatus()) + "/" + s.FallText))
                        && load.Game.Context.Services.Get<OutpostState>().IsAbandoned(catalog.Sectors.Require(SsCutSector));
                    reloadMatches = loaded && sameHash && sameStatus;
                    if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA") + (sameStatus ? string.Empty : " · ESTADO DISTINTO");
                    twin.Dispose();
                    twin = load.Game;
                }
            }

            StatusLedger ls = ledgers[supplied], lcut = ledgers[cut];

            SectorIntegrityState iSup = supplied.Context.Services.Get<SectorIntegrityState>(), iCut = cut.Context.Services.Get<SectorIntegrityState>();
            PerimeterState pCut = cut.Context.Services.Get<PerimeterState>();
            FrontSector ziCut = pCut.Find(SsCutSector);
            SectorIntegrity zi = iCut.Of(ziCut);
            OutpostState oCut = cut.Context.Services.Get<OutpostState>();
            foreach (var col in new[] { ("ABASTECIDA", supplied, iSup, ls), ("CORTE", cut, iCut, lcut) })
            {
                SectorIntegrityState st = col.Item3;
                StatusLedger l = col.Item4;
                Line(col.Item1 + ": " + st.SitrepClause() + " · " + st.TotalChanges + " CAMBIOS DE ESTADO · " + st.TotalBreaches + " INFILTRACIONES · " + F(Math.Round(st.TotalControlLost))
                    + " PUNTOS DE CONTROL PERDIDOS · " + st.TotalFalls + " CAÍDOS" + (l.Falls.Count > 0 ? " (" + string.Join(", ", l.Falls) + ")" : string.Empty));
                Line("   ZI: ÁMBAR " + Minute(l.AmberAt) + " · ROJO " + Minute(l.RedAt) + " · CAÍDO " + Minute(l.FallAt) + " · ÍNDICE MÍNIMO " + SectorIntegrityState.Percent(l.MinIndex)
                    + " · CONTROL MÍNIMO " + SectorIntegrityState.Points(l.MinControl) + " · HORAS POR ESTADO (24 H) " + string.Join("/", st.Of(col.Item2.Context.Services.Get<PerimeterState>().Find(SsCutSector)).HoursByStatus()));
                if (l.FallAt > 0 || col.Item1 == "CORTE")
                {
                    Line("   CONTACTOS DE LOS VECINOS DE ZI TRAS SU CAÍDA: " + (l.NeighbourContactsEnd - l.NeighbourContactsAtFall));
                }
            }

            int neighbourSup = ls.NeighbourContactsEnd - ls.NeighbourContactsAtFall, neighbourCut = lcut.NeighbourContactsEnd - lcut.NeighbourContactsAtFall;
            Line("CONTACTOS EN LOS VECINOS DE ZI DESDE LA CAÍDA: ABASTECIDA " + neighbourSup + " · CORTE " + neighbourCut + " (×" + F(Math.Round(neighbourCut / Math.Max(1.0, neighbourSup), 2)) + ")");
            Line(lcut.LinkText.Length > 0 ? lcut.LinkText : "SIN PARTE DE SEGUIMIENTO DE INTEGRIDAD");
            Line(lcut.AmberText.Length > 0 ? lcut.AmberText : "SIN PARTE DE ÁMBAR EN ZI");
            Line(lcut.RedText.Length > 0 ? "[" + lcut.RedPrecedence + "] " + lcut.RedText : "SIN PARTE DE ROJO EN ZI");
            Line(lcut.BreachText.Length > 0 ? lcut.BreachText : "SIN PARTE DE INFILTRACIÓN EN ZI");
            Line(lcut.FallText.Length > 0 ? "[" + lcut.FallPrecedence + "] " + lcut.FallText : "SIN PARTE DE CAÍDA DE ZI");
            Line("ÓRDENES AL SECTOR CAÍDO: CONVOY " + (convoy != null ? ConvoyOrderResults.Label(convoy.Result) : "SIN ORDEN") + " · ESCUADRA " + (form != null ? GarrisonResults.Label(form.Result) : "SIN ORDEN"));
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);
            if (redPanel != null)
            {
                Line("PANEL CON ZI EN ROJO:");
                foreach (string t in redPanel) Line("   " + t);
            }

            if (fallPanel != null)
            {
                Line("PANEL DOS HORAS DESPUÉS DE LA CAÍDA DE ZI:");
                foreach (string t in fallPanel) Line("   " + t);
            }
            string sitrep = pCut.LastSitrep;
            int at = sitrep.IndexOf("ESTADO DE LOS SECTORES: ", StringComparison.Ordinal);
            Line(at >= 0 ? sitrep.Substring(at) : "SIN ESTADO DE LOS SECTORES EN EL PARTE: " + sitrep);

            report.Check("ESTADO DE SECTOR: enlace con todos los sectores en seguimiento, control completo y parte del Mando del Perímetro",
                iSup.Active && iCut.Active && iCut.Sectors.Count == pCut.Sectors.Count && lcut.LinkText.StartsWith("INTEGRIDAD DE LOS SECTORES EN SEGUIMIENTO: ", StringComparison.Ordinal));
            report.Check("ESTADO DE SECTOR: con los convoyes ZI no cae ni baja del ámbar y conserva el control del interior por encima del 40 %",
                ls.FallAt < 0 && ls.RedAt < 0 && ls.MinControl > SectorIntegrityState.DangerControl);
            report.Check("ESTADO DE SECTOR: sin convoyes ZI pasa de verde a ámbar y a rojo, con partes de cambio de estado, su factor limitante y precedencia",
                lcut.AmberAt > SsCutFrom && lcut.RedAt > lcut.AmberAt && lcut.AmberText.Contains(": ESTADO ÁMBAR (ANTES VERDE)") && lcut.AmberText.Contains(". LIMITA: ")
                && lcut.RedText.Contains("CADA INFECTADO INFILTRADO CUESTA") && lcut.RedPrecedence >= Precedence.Priority);
            report.Check("ESTADO DE SECTOR: los partes de infiltración llevan el control del interior que se pierde",
                lcut.BreachText.Contains(". CONTROL DEL INTERIOR ") && iCut.TotalBreaches > 0 && Math.Abs(iCut.TotalControlLost - cut.Context.Counters.Get(CombatCounters.ControlLost)) < 1);
            report.Check("ESTADO DE SECTOR: ZI cae con el control a cero: parte flash, repliegue bajo presión con bajas, posiciones arrasadas y depósito del puesto perdido",
                lcut.FallAt > lcut.RedAt && zi.Fallen && ziCut.Fallen && lcut.FallPrecedence == Precedence.Flash && lcut.FallText.Contains("ZI: SECTOR CAÍDO")
                && lcut.FallText.Contains("BAJO PRESIÓN") && lcut.FallText.Contains("POSICIONES ARRASADAS: ") && lcut.FallText.Contains("DEPÓSITO DEL PUESTO PERDIDO: ")
                && ziCut.Squads.Count == 0 && ziCut.Positions.Where(x => x.Built).All(x => x.Integrity <= 1e-9) && oCut.IsAbandoned(ziCut.Sector)
                && cut.Context.Counters.Get(CombatCounters.SectorFalls) == iCut.TotalFalls);
            report.Check("ESTADO DE SECTOR: la guarnición replegada llega a base central dejando atrás las armas de dotación",
                cut.Log.FindLatestContaining("ABANDONADA EN EL SECTOR CAÍDO").IsValid && cut.Context.Services.Get<GarrisonState>().Squads.All(q => q.Sector != ziCut));
            report.Check("ESTADO DE SECTOR: sin contactos propios en el sector caído; sus vecinos cargan con la presión y reciben más contactos que con ZI en pie",
                lcut.OwnContactsAtFall == ziCut.Contacts && ziCut.Left.Pressure > 1 && ziCut.Right.Pressure > 1 && neighbourCut > neighbourSup);
            report.Check("ESTADO DE SECTOR: el sector caído rechaza convoyes y guarnición",
                convoy != null && convoy.Result == ConvoyOrderResult.SectorLost && form != null && form.Result == GarrisonResult.Fallen);
            report.Check("PANEL ESTADO DEL SECTOR: estado, índice y umbrales, cinco factores con el limitante, control del interior, infiltraciones y 24 h; con ZI caído, el balance de la caída",
                redPanelSound && fallPanelSound);
            report.Check("ESTADO DE SECTOR: el parte de situación lleva el estado de cada sector",
                sitrep.Contains("ESTADO DE LOS SECTORES: ") && sitrep.Contains("ZI CAÍDO"));
            report.Check("ESTADO DE SECTOR: gemela guardada con ZI caído, idéntica hasta el final",
                reloadMatches && cut.ComputeStateHash() == twin.ComputeStateHash());

            long measured = tps * 1440L;
            var watchModel = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) new PerimeterModel().Refresh(twin);
            watchModel.Stop();
            double msRefresh = watchModel.Elapsed.TotalMilliseconds / 20;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            twin.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON EL ESTADO DE LOS SECTORES: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture)
                + " B/CICLO · REFRESCO COMPLETO DE LA PESTAÑA " + msRefresh.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
            report.Check("ESTADO DE SECTOR: coste estable (< 45 µs y < 128 B por ciclo; refresco completo de la pestaña < 10 ms)", usPerTick < 45 && bytesPerTick < 128 && msRefresh < 10);
            supplied.Dispose();
            cut.Dispose();
            twin.Dispose();
        }

        /// <summary>Minuto de la columna en hora de campaña (la campaña empieza el día 1 a las 06:00).</summary>
        private static string Minute(int minute)
        {
            if (minute < 0) return "NO";
            int t = minute + 360;
            return "DÍA " + (t / 1440 + 1) + " " + (t % 1440 / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (t % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        private static PerimeterModel StatusModel(GameManager g, out SectorStatusPanel panel, out PerimeterSectorRow row)
        {
            var model = new PerimeterModel();
            model.Select(SsCutSector);
            model.Refresh(g);
            panel = model.SectorStatus;
            row = model.Sectors.First(r => r.Id == SsCutSector);
            return model;
        }

        private static string[] PanelLines(PerimeterModel model, SectorStatusPanel p, PerimeterSectorRow row)
        {
            var lines = new List<string> { model.StatusSummary, row.Title + " · " + row.StatusLabel + " · " + row.StatusLine, p.StatusText, p.ThresholdText };
            lines.AddRange(p.Factors.Select(f => f.Title + (f.Limiting ? " · LIMITA" : string.Empty) + " · " + f.ValueText));
            lines.Add(p.ControlText);
            lines.Add(p.BreachText);
            lines.Add(p.HistoryText);
            lines.Add(p.HoursText + " [" + string.Join(string.Empty, p.Hours.Select(h => h < 0 ? "·" : "VARC"[h].ToString())) + "]");
            lines.Add(p.FallText);
            lines.Add(p.TotalsText);
            return lines.ToArray();
        }

        /// <summary>Estado de ZI, partes y contactos de sus vecinos en una columna.</summary>
        private static void ObserveStatus(GameManager g, int minute, StatusLedger l, GameManager other, StatusLedger otherLedger)
        {
            SectorIntegrityState st = g.Context.Services.Get<SectorIntegrityState>();
            if (!st.Active) return;
            if (l.LinkText.Length == 0) l.LinkText = g.Log.FindLatestContaining("INTEGRIDAD DE LOS SECTORES EN SEGUIMIENTO").Message ?? string.Empty;
            FrontSector f = g.Context.Services.Get<PerimeterState>().Find(SsCutSector);
            SectorIntegrity s = st.Of(f);
            if (!s.Fallen)
            {
                l.MinControl = Math.Min(l.MinControl, s.Control);
                l.MinIndex = Math.Min(l.MinIndex, s.Index);
            }

            if (l.AmberAt < 0 && s.Status >= Data.Definitions.SectorStatus.Amber)
            {
                l.AmberAt = minute;
                l.AmberText = g.Log.FindLatestContaining("ZI: ESTADO ").Message ?? string.Empty;
            }

            if (l.RedAt < 0 && s.Status >= Data.Definitions.SectorStatus.Red)
            {
                l.RedAt = minute;
                LogEntry e = g.Log.FindLatestContaining("ZI: ESTADO ROJO");
                l.RedText = e.Message ?? string.Empty;
                l.RedPrecedence = e.Precedence;
            }

            if (l.BreachText.Length == 0 && minute > SsCutFrom)
            {
                LogEntry e = g.Log.FindLatestContaining(". CONTROL DEL INTERIOR ");
                if (e.IsValid && e.Message.StartsWith("ZI", StringComparison.Ordinal)) l.BreachText = e.Message;
            }

            for (int i = 0; i < st.Sectors.Count; i++)
            {
                SectorIntegrity x = st.Sectors[i];
                if (x.Fallen && x.FallenAt == st.Minute && !l.Falls.Contains(x.Callsign)) l.Falls.Add(x.Callsign + " " + Minute(minute));
            }

            if (l.FallAt < 0 && s.Fallen)
            {
                l.FallAt = minute;
                LogEntry e = g.Log.FindLatestContaining("ZI: SECTOR CAÍDO");
                l.FallText = e.Message ?? string.Empty;
                l.FallPrecedence = e.Precedence;
                l.OwnContactsAtFall = f.Contacts;
                l.NeighbourContactsAtFall = f.Left.Contacts + f.Right.Contacts;
                if (other != null && otherLedger != null)
                {
                    FrontSector o = other.Context.Services.Get<PerimeterState>().Find(SsCutSector);
                    otherLedger.NeighbourContactsAtFall = o.Left.Contacts + o.Right.Contacts;
                }
            }

            l.NeighbourContactsEnd = f.Left.Contacts + f.Right.Contacts;
        }

        /// <summary>
        /// Minuto 1: centro de rutas y enlace con los sectores. Cada 6 h, convoyes simulados: cada línea de
        /// cada puesto queda a 3 días de su gasto. La columna de corte deja a ZI sin ningún convoy desde el
        /// día 3; a un puesto abandonado no llega nada.
        /// </summary>
        private static void StatusActionsOf(GameManager g, int minute, bool cut)
        {
            if (minute == 1)
            {
                UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently(PerimeterState.Unlock);
                return;
            }

            // 0.0.51: ZI en explotación intensiva en las tres columnas (con CE sostenido el corte vuelve a pesar).
            HoldIntensive(g, SsCutSector);
            if (minute % SsRefillMinutes != 0) return;
            OutpostState outposts = g.Context.Services.Get<OutpostState>();
            if (!outposts.Initialized) return;
            foreach (Outpost o in outposts.Outposts)
            {
                if (o.Fallen) continue;
                if (cut && minute >= SsCutFrom && o.Sector.Id == SsCutSector) continue;
                foreach (OutpostUpkeepLine l in o.Lines)
                {
                    double target = Math.Ceiling(o.RateOf(l, 1) * OutpostState.InitialDays);
                    if (o.Stock.Get(l.Item) < target) o.Stock.SetAmount(l.Item, target);
                }
            }
        }
    }
}
