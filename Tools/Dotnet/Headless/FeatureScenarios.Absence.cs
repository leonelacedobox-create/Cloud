using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Directorate;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Orders;
using Retaguardia.Presentation;
using Retaguardia.Progression.Staff;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>
        /// 0.0.92: pruebas de progreso fuera de línea. Una campaña de dos días con dirección de producción, Estado Mayor y
        /// órdenes permanentes se archiva con un reloj inyectado y se recupera tras 1 h, 8 h y 24 h reales (60 horas, 20 y
        /// 60 días de campaña) por tramos, como el anfitrión. Cada recuperación se compara con un gemelo en línea llevado
        /// minuto a minuto desde el mismo archivo: huella, cada renglón del parte (antes, después y mínimo), disparos por
        /// calibre, carga entregada, alertas, partes por precedencia y balance de existencias. Después, las reglas de alto
        /// (caída de sector y alerta FLASH) contra el minuto del suceso en el gemelo, la campaña archivada en pausa, el
        /// régimen sin cómputo, la velocidad en la cabecera, el parte a la vista y el coste por cuadro.
        /// </summary>
        private static void Absence(Report report, ulong seed)
        {
            DateTime t0 = new DateTime(2026, 9, 1, 6, 0, 0, DateTimeKind.Utc);
            DateTime now = t0;
            var storage = new MemorySaveStorage();
            var options = new SaveOptions { DeferOfflineProgress = true };
            var service = new SaveGameService(storage, options, () => now);
            Func<GameConfig, GameManager> factory = cfg => Program.CreateGameUnstarted(cfg);

            GameManager g = AbsCampaign(seed);
            GameCatalog catalog = g.Context.Services.Get<GameCatalog>();
            AbsenceCatalog absence = catalog.Absence;
            int tps = g.Config.TicksPerSecond;
            g.SetSpeed(SimSpeed.X2);
            service.Save(g, SaveReason.Shutdown);
            Line("CAMPAÑA ARCHIVADA EN " + g.CurrentTime + " · CICLO " + g.Engine.CompletedTicks.ToString("#,0", CultureInfo.InvariantCulture)
                 + " · INTEGRIDAD " + AbsPct(g.Context.Gauges.Read("cmb.integrity.mean")) + " · ÓRDENES " + g.Context.Services.Get<RouteOrderState>().Orders.Count
                 + " · DIRECCIÓN " + (DirectorateState.IsActive(g.Context) ? "DELEGADA" : "SIN DELEGAR"));
            g.Dispose();

            // ------------------------------------------------------------ Gemelo en línea desde el mismo archivo
            options.ApplyOfflineProgress = false;
            GameManager twin = service.Load(factory, new GameConfig()).Game;
            options.ApplyOfflineProgress = true;
            var tracker = new AbsTwin(twin, absence, catalog);
            LoadOutcome headerLoad = service.Load(factory, new GameConfig());
            report.Check("AUSENCIA · ARCHIVO: la cabecera lleva la velocidad del mando (X2) y el gemelo restaurado sin cómputo parte del mismo ciclo",
                headerLoad.Header.Speed == SimSpeed.X2 && twin != null && twin.State == GameState.Running
                && headerLoad.Game.ComputeStateHash() == twin.ComputeStateHash());
            headerLoad.Game.Dispose();
            long twinDone = 0;

            bool allHashes = true, allRows = true, allCalibers = true, allPosts = true, allStock = true, allLows = true, allCounters = true;
            var rowFaults = new List<string>();
            double worstFrame = 0, worstCollected = 0, worstPause = 0, costPerMillion = 0, dayCost = 0;
            int collections = 0;
            int frames = 0;
            OfflineReport last = null;
            var made = new Dictionary<int, double>();
            var fallen = new Dictionary<int, double>();
            foreach (int hours in new[] { 1, 8, 24 })
            {
                // El montón que dejan los escenarios anteriores de la batería no es de la recuperación: se compacta antes de medirla.
                GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(2, GCCollectionMode.Forced, true, true);
                GC.WaitForPendingFinalizers();
                now = t0.AddHours(hours);
                var watch = Stopwatch.StartNew();
                LoadOutcome outcome = service.Load(factory, new GameConfig());
                OfflineCatchUp catchUp = outcome.PendingOffline;
                var frameWatch = new Stopwatch();
                int localFrames = 0;
                while (!catchUp.Done)
                {
                    int gen2 = GC.CollectionCount(2);
                    TimeSpan paused = GC.GetTotalPauseDuration();
                    frameWatch.Restart();
                    while (!catchUp.Done && frameWatch.Elapsed.TotalMilliseconds < 12) catchUp.Advance(6L * tps);
                    double ms = frameWatch.Elapsed.TotalMilliseconds;
                    if (GC.CollectionCount(2) != gen2)
                    {
                        // Cuadro con recolección completa del montón: es del entorno .NET de la prueba, no de la simulación.
                        collections++;
                        worstCollected = Math.Max(worstCollected, ms);
                    }
                    else
                    {
                        // Tampoco cuenta la pausa de una recolección parcial (0.0.96): tras la suite entera, el montón guarda la basura
                        // de los escenarios anteriores, y esa pausa llevaba un cuadro por encima de 60 ms también en la base.
                        double pause = (GC.GetTotalPauseDuration() - paused).TotalMilliseconds;
                        worstPause = Math.Max(worstPause, pause);
                        worstFrame = Math.Max(worstFrame, ms - pause);
                    }
                    localFrames++;
                }

                OfflineReport r = outcome.FinishOffline();
                double seconds = watch.Elapsed.TotalSeconds;
                frames += localFrames;
                costPerMillion = Math.Max(costPerMillion, seconds / (r.Ticks / 1e6));
                if (hours == 24) dayCost = seconds;
                tracker.Advance(r.Ticks - twinDone);
                twinDone = r.Ticks;
                GameManager back = outcome.Game;
                last = r;

                bool hash = r.Ticks == hours * 36000L && back.ComputeStateHash() == twin.ComputeStateHash();
                allHashes &= hash;
                foreach (AbsenceSection section in r.Sections)
                {
                    foreach (AbsenceRow row in section.Rows)
                    {
                        double before = tracker.Before(row.Gauge), after = twin.Context.Gauges.Read(row.Gauge);
                        if (!AbsSame(before, row.Before) || !AbsSame(after, row.After))
                        {
                            allRows = false;
                            rowFaults.Add(hours + "H " + row.Gauge);
                        }

                        if (row.Definition.Mode == AbsenceMode.Low && !AbsSame(tracker.Low(row.Gauge), row.Low))
                        {
                            allLows = false;
                            rowFaults.Add(hours + "H MÍN. " + row.Gauge + " " + row.Low + "/" + tracker.Low(row.Gauge));
                        }
                    }
                }

                made[hours] = r.Row("abs.prod.rounds").Delta;
                fallen[hours] = twin.Context.Counters.Get("cmb.sector.falls");
                double firedTotal = r.Row("abs.cons.fired.total").Delta;
                double perCaliber = 0;
                foreach (CaliberDefinition c in catalog.Calibers)
                {
                    AbsenceRow row = r.RowOf(GaugeKeys.Fired + c.Id);
                    if (row == null) continue;
                    perCaliber += row.Delta;
                }

                allCalibers &= Math.Abs(firedTotal - perCaliber) < 1e-6 && firedTotal >= 0;
                allCounters &= AbsSame(r.Row("abs.log.delivered").Delta, tracker.Delta("counter:log.delivered.kg"))
                               && AbsSame(r.Row("abs.alert.raised").Delta, tracker.Delta("counter:cmb.alerts.raised"))
                               && AbsSame(r.Row("abs.alert.flash").Delta, tracker.Delta("counter:cmb.alerts.flash"))
                               && AbsSame(r.Row("abs.front.falls").Delta, tracker.Delta("counter:cmb.sector.falls"));
                allPosts &= r.FlashPosts == tracker.Posted(Precedence.Flash) && r.ImmediatePosts == tracker.Posted(Precedence.Immediate)
                            && r.PriorityPosts == tracker.Posted(Precedence.Priority) && r.RoutinePosts == tracker.Posted(Precedence.Routine)
                            && r.Dispatches.Count == Math.Min(OfflineProgress.MaxDispatches, r.FlashPosts + r.ImmediatePosts);
                allStock &= tracker.StockMatches(r.Changes);

                Line(string.Format(CultureInfo.InvariantCulture,
                    "{0,2} H FUERA DE LÍNEA: {1} → {2} · {3:#,0} CICLOS EN {4:0.0} S ({5} CUADROS DE 12 MS) · HUELLA {6}",
                    hours, r.FromTime, r.ToTime, r.Ticks, seconds, localFrames, hash ? "IDÉNTICA" : "DISTINTA"));
                Line("     " + string.Join(" · ", r.SummaryRows.Select(x => x.Brief)) + " · PARTES " + r.FlashPosts + " FLASH / " + r.ImmediatePosts + " INMEDIATOS / "
                     + r.PriorityPosts + " PRIORITARIOS / " + r.RoutinePosts + " RUTINA");
                AbsenceRow mean = r.Row("abs.front.mean"), fuel = r.Row("abs.cons.fuel");
                Line("     INTEGRIDAD " + (mean != null ? mean.Text : "---") + " · COMBUSTIBLE " + (fuel != null ? fuel.Text : "---")
                     + " · DISPARADO " + firedTotal.ToString("#,0", CultureInfo.InvariantCulture) + " (" + string.Join(", ", catalog.Calibers
                         .Select(c => r.RowOf(GaugeKeys.Fired + c.Id)).Where(x => x != null && x.Delta > 0).Select(x => x.Label.Replace("DISPARADO ", string.Empty) + " " + x.Delta.ToString("#,0", CultureInfo.InvariantCulture))) + ")");
                if (hours < 24) back.Dispose();
            }

            report.Check("AUSENCIA · 1 H, 8 H Y 24 H: 36 000, 288 000 Y 864 000 CICLOS POR TRAMOS, CON LA MISMA HUELLA QUE EL GEMELO EN LÍNEA", allHashes);
            // 0.0.95: la dirección mantiene la reserva de repuestos; sin ella las fundiciones averiadas dejaban la planta
            // parada y 8 h fabricaban lo mismo que 1 h.
            report.Check("AUSENCIA · PLANTA DESATENDIDA: CON LA DIRECCIÓN DELEGADA LA FABRICACIÓN CRECE CON LA AUSENCIA MIENTRAS EL FRENTE AGUANTA (1 H "
                         + AbsNum(made[1]) + ", 8 H " + AbsNum(made[8]) + ", 24 H " + AbsNum(made[24]) + ")",
                made[1] > 0 && made[8] >= 1.5 * made[1] && (made[24] > made[8] || fallen[24] > fallen[8] || fallen[8] >= catalog.Sectors.Count));
            report.Check("AUSENCIA · RENGLONES: cada renglón del parte lee antes y después lo mismo que el gemelo, y cada mínimo es el del gemelo minuto a minuto"
                         + (rowFaults.Count > 0 ? " (" + string.Join("; ", rowFaults.Take(4)) + ")" : string.Empty), allRows && allLows);
            report.Check("AUSENCIA · CONSUMO: los disparos por calibre suman el total disparado; carga entregada, alertas, alertas FLASH y caídas son las del gemelo",
                allCalibers && allCounters);
            report.Check("AUSENCIA · RADIO: partes FLASH, INMEDIATO, PRIORITARIO y RUTINA iguales a los del gemelo; el parte conserva por escrito los INMEDIATO y FLASH",
                allPosts);
            report.Check("AUSENCIA · EXISTENCIAS: el balance de existencias del parte es el del gemelo, artículo a artículo", allStock);
            Line(string.Format(CultureInfo.InvariantCulture, "COSTE: 24 H EN {0:0.0} S · HASTA {1:0.0} S POR MILLÓN DE CICLOS EN LA FASE MÁS ACTIVA · {2} CUADROS · EL MÁS LARGO {3:0.0} MS"
                + " SIN LAS PAUSAS DE LAS RECOLECCIONES PARCIALES (HASTA {6:0.0} MS) · {4} CON RECOLECCIÓN COMPLETA DEL MONTÓN (HASTA {5:0.0} MS)",
                dayCost, costPerMillion, frames, worstFrame, collections, worstCollected, worstPause));
            report.Check("AUSENCIA · COSTE: 24 h fuera de línea se recuperan en menos de 30 s, en tramos de seis minutos de campaña, y ningún cuadro de la recuperación pasa de 60 ms (fuera de las recolecciones completas del montón y sin las pausas de las parciales)",
                dayCost < 30 && worstFrame < 60);

            // ------------------------------------------------------------ Parte a la vista
            var model = new AbsenceModel();
            model.Refresh(null, last);
            bool upper = model.Header.All(p => p.Key == p.Key.ToUpperInvariant() && p.Value == p.Value.ToUpperInvariant())
                         && model.Blocks.All(b => b.Title == b.Title.ToUpperInvariant() && b.Lines.All(l => l.Label == l.Label.ToUpperInvariant() && l.Value == l.Value.ToUpperInvariant()))
                         && model.Notes.All(n => n.Text == n.Text.ToUpperInvariant());
            int shownLines = model.Blocks.Sum(b => b.Lines.Count);
            var lower = model.Header.Select(p => p.Key + ": " + p.Value).Concat(model.Blocks.SelectMany(b => b.Lines.Select(l => b.Title + " / " + l.Label + ": " + l.Value)))
                .Concat(model.Notes.Select(n => n.Text)).Where(t => t != t.ToUpperInvariant()).ToList();
            foreach (string t in lower.Take(4)) Line("     EN MINÚSCULAS: " + t);
            Line("PARTE A LA VISTA (24 H): " + model.Header.Count + " DATOS DE CABECERA · " + model.Blocks.Count + " SECCIONES · " + shownLines + " RENGLONES · "
                 + model.Notes.Count + " PARTES POR ESCRITO · " + model.Status);
            foreach (KeyValuePair<string, string> p in model.Header) Line("     " + p.Key + ": " + p.Value);
            report.Check("AUSENCIA · PARTE: cabecera, las cinco secciones de absence.json con renglones, existencias y partes escritos, todo en mayúsculas; ASUMIR lo retira",
                model.Open && upper && model.Blocks.Count(b => absence.Sections.Any(s => s.Name == b.Title)) == absence.Sections.Count && shownLines > 20
                && AbsAcknowledged(model));

            // ------------------------------------------------------------ Reglas de alto
            foreach (string halt in new[] { "abs.halt.flash", "abs.halt.fall" })
            {
                AbsenceDefinition rule = absence.Halt(halt);
                options.OfflineRegime = halt;
                now = t0.AddHours(24);
                var watch = Stopwatch.StartNew();
                LoadOutcome outcome = service.Load(factory, new GameConfig());
                while (!outcome.PendingOffline.Advance(6000))
                {
                }

                OfflineReport r = outcome.FinishOffline();
                double seconds = watch.Elapsed.TotalSeconds;

                options.ApplyOfflineProgress = false;
                GameManager haltTwin = service.Load(factory, new GameConfig()).Game;
                options.ApplyOfflineProgress = true;
                double baseline = haltTwin.Context.Gauges.Read(rule.Gauge);
                long ticks = 0;
                while (ticks < r.PlannedTicks && haltTwin.Context.Gauges.Read(rule.Gauge) <= baseline)
                {
                    haltTwin.Step(tps);
                    ticks += tps;
                }

                bool twinHalts = haltTwin.Context.Gauges.Read(rule.Gauge) > baseline;
                bool same = r.Halted == twinHalts && r.Ticks == ticks && outcome.Game.ComputeStateHash() == haltTwin.ComputeStateHash();
                bool paused = !r.Halted || (outcome.Game.Speed == SimSpeed.Paused && outcome.Game.Log.FindLatestContaining("PARTE DE AUSENCIA").Precedence == Precedence.Immediate);
                Line(rule.Name + ": " + (r.Halted ? "ALTO A LAS " + r.HaltedAt + " TRAS " + AbsenceModel.CampaignSpan(r.SimulatedSeconds) + " DE CAMPAÑA (" + r.Ticks.ToString("#,0", CultureInfo.InvariantCulture) + " CICLOS)"
                    : "SIN SUCESO EN " + AbsenceModel.CampaignSpan(r.SimulatedSeconds) + " DE CAMPAÑA") + string.Format(CultureInfo.InvariantCulture, " · {0:0.0} S · GEMELO {1}", seconds, same ? "CONFORME" : "DISTINTO"));
                Line("     " + r.Summary);
                report.Check("AUSENCIA · " + rule.Name + ": el cómputo se detiene al cierre del minuto del suceso en el gemelo, con la misma huella, y la campaña queda en pausa con parte INMEDIATO",
                    same && paused && (halt != "abs.halt.flash" || r.Halted));
                outcome.Game.Dispose();
                haltTwin.Dispose();
            }

            // ------------------------------------------------------------ Pausa del mando y régimen sin cómputo
            options.OfflineRegime = OfflineProgress.Full;
            now = t0;
            GameManager pausedGame = service.Load(factory, new GameConfig()).Game;
            long pausedTick = pausedGame.Engine.CompletedTicks;
            pausedGame.SetSpeed(SimSpeed.Paused);
            service.Save(pausedGame, SaveReason.Manual);
            pausedGame.Dispose();
            now = t0.AddHours(8);
            LoadOutcome pausedLoad = service.Load(factory, new GameConfig());
            OfflineReport pausedReport = pausedLoad.FinishOffline();
            bool pauseHonoured = pausedReport.ArchivedPaused && pausedReport.Ticks == 0 && pausedLoad.Game.Engine.CompletedTicks == pausedTick && pausedReport.Reported;
            pausedLoad.Game.Dispose();
            options.OfflineRegime = OfflineProgress.None;
            now = t0;
            GameManager noneGame = service.Load(factory, new GameConfig()).Game;
            noneGame.SetSpeed(SimSpeed.X1);
            service.Save(noneGame, SaveReason.Manual);
            noneGame.Dispose();
            now = t0.AddHours(8);
            LoadOutcome noneLoad = service.Load(factory, new GameConfig());
            OfflineReport noneReport = noneLoad.FinishOffline();
            bool noneHonoured = noneReport.Disabled && noneReport.Ticks == 0 && noneLoad.Game.Engine.CompletedTicks == pausedTick;
            noneLoad.Game.Dispose();
            options.OfflineRegime = OfflineProgress.Full;
            Line("PAUSA DEL MANDO: " + pausedReport.Summary);
            Line("RÉGIMEN SIN CÓMPUTO: " + noneReport.Summary);
            report.Check("AUSENCIA · PAUSA Y RÉGIMEN: una campaña archivada en pausa y el régimen SIN CÓMPUTO no avanzan ni un ciclo tras 8 h y lo dicen en el parte",
                pauseHonoured && noneHonoured);

            twin.Dispose();
            last = null;
        }

        private static bool AbsAcknowledged(AbsenceModel model)
        {
            model.Acknowledge();
            bool gone = !model.Open;
            model.Reopen();
            return gone && model.Open;
        }

        private static bool AbsSame(double a, double b) => (double.IsNaN(a) && double.IsNaN(b)) || Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Abs(a));

        private static string AbsNum(double v) => v.ToString("#,0", CultureInfo.InvariantCulture).Replace(',', ' ');

        private static string AbsPct(double v) => double.IsNaN(v) ? "---" : Math.Round(v * 100).ToString(CultureInfo.InvariantCulture) + " %";

        /// <summary>Campaña de dos días llevada por el operador, con la retaguardia delegada para quedarse sola.</summary>
        private static GameManager AbsCampaign(ulong seed)
        {
            GameManager g = Program.CreateGame(seed);
            g.Start();
            IndustryOperator ops = MidOperator(true, -1);
            var ledger = new Phase3Ledger();
            int tps = g.Config.TicksPerSecond;
            for (int minute = 1; minute <= 2 * 1440; minute++)
            {
                if (minute % 5 == 1) ops.Decide(g);
                if (minute % 5 == 0 || minute % 20 == 0) EarlyLogistics(g, minute, ledger);
                g.Step(tps);
            }

            foreach (Delegation d in new[] { Delegation.Orders, Delegation.Works, Delegation.Balance }) g.Enqueue(new SetDelegationCommand(d, true));
            foreach (StaffArea a in new[] { StaffArea.Research, StaffArea.Doctrine, StaffArea.Contracts }) g.Enqueue(new SetHqDelegationCommand(a, true));
            foreach (SectorDefinition sector in g.Context.Services.Get<GameCatalog>().Sectors)
            {
                g.Enqueue(new CreateRouteOrderCommand(string.Empty, sector.Id, ConvoyKind.Pallets));
                g.Enqueue(new CreateRouteOrderCommand(string.Empty, sector.Id, ConvoyKind.Fuel));
            }

            g.Step(tps);
            return g;
        }

        /// <summary>Gemelo en línea: lecturas al salir, mínimos minuto a minuto, partes por precedencia y existencias.</summary>
        private sealed class AbsTwin
        {
            private readonly GameManager _g;
            private readonly Dictionary<string, double> _before = new Dictionary<string, double>();
            private readonly Dictionary<string, double> _low = new Dictionary<string, double>();
            private readonly long[] _posted = new long[LogLabels.PrecedenceCount];
            private readonly EconomyState _eco;
            private readonly double[] _stock;

            public AbsTwin(GameManager g, AbsenceCatalog absence, GameCatalog catalog)
            {
                _g = g;
                foreach (AbsenceDefinition l in absence.Lines)
                {
                    IEnumerable<string> keys = l.Expand == AbsenceExpand.Sectors ? catalog.Sectors.Select(s => l.Gauge + s.Id)
                        : l.Expand == AbsenceExpand.Calibers ? catalog.Calibers.Select(c => l.Gauge + c.Id)
                        : new[] { l.Gauge };
                    foreach (string k in keys)
                    {
                        double v = g.Context.Gauges.Read(k);
                        _before[k] = v;
                        if (l.Mode == AbsenceMode.Low) _low[k] = v;
                    }
                }

                foreach (string k in new[] { "counter:log.delivered.kg", "counter:cmb.alerts.raised", "counter:cmb.alerts.flash", "counter:cmb.sector.falls" })
                    if (!_before.ContainsKey(k)) _before[k] = g.Context.Gauges.Read(k);
                for (int p = 0; p < _posted.Length; p++) _posted[p] = g.Log.PostedWith((Precedence)p);
                _eco = g.Context.Services.Get<EconomyState>();
                _stock = new double[_eco.Catalog.Count];
                for (int i = 0; i < _stock.Length; i++) _stock[i] = _eco.Base.Get(new ItemId(i));
            }

            /// <summary>Avanza minuto a minuto anotando los mínimos, como la recuperación.</summary>
            public void Advance(long ticks)
            {
                int tps = _g.Config.TicksPerSecond;
                var keys = _low.Keys.ToArray();
                for (long done = 0; done < ticks; done += tps)
                {
                    _g.Step(Math.Min(tps, ticks - done));
                    foreach (string k in keys)
                    {
                        double v = _g.Context.Gauges.Read(k);
                        if (double.IsNaN(v)) continue;
                        double low = _low[k];
                        if (double.IsNaN(low) || v < low - 1e-12) _low[k] = v;
                    }
                }
            }

            public double Before(string key) => _before.TryGetValue(key, out double v) ? v : double.NaN;

            public double Low(string key) => _low.TryGetValue(key, out double v) ? v : double.NaN;

            public double Delta(string key) => _g.Context.Gauges.Read(key) - Before(key);

            public long Posted(Precedence p) => _g.Log.PostedWith(p) - _posted[(int)p];

            public bool StockMatches(IReadOnlyList<KeyValuePair<string, double>> changes)
            {
                var expected = new List<KeyValuePair<string, double>>();
                foreach (ItemId item in _eco.Catalog.DisplayOrder)
                {
                    double d = _eco.Base.Get(item) - _stock[item.Index];
                    if (Math.Abs(d) >= 0.005) expected.Add(new KeyValuePair<string, double>(_eco.Catalog[item].Abbreviation, d));
                }

                if (expected.Count != changes.Count) return false;
                for (int i = 0; i < expected.Count; i++)
                    if (expected[i].Key != changes[i].Key || !AbsSame(expected[i].Value, changes[i].Value)) return false;
                return true;
            }
        }
    }
}
