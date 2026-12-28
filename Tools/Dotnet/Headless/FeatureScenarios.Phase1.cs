using System;
using System.Globalization;
using System.IO;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Planning;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>
        /// 0.0.10, cierre de la fase 1: 72 h de campaña jugadas solo a través de los modelos de la
        /// interfaz (lo mismo que puede pulsar el jugador), con autoguardado a disco cada 10 min,
        /// reinicio del proceso desde disco cada 12 h comparado con una partida de control que
        /// nunca se reinicia, una ausencia de 30 min reales con progreso fuera de línea, y
        /// medición de coste por ciclo, memoria asignada y tamaño del archivo.
        /// </summary>
        private static void Phase1Campaign(Report report, ulong seed)
        {
            string dir = Path.Combine(Path.GetTempPath(), "retaguardia-fase1-" + seed.ToString(CultureInfo.InvariantCulture));
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            var now = new DateTime(2026, 1, 1, 6, 0, 0, DateTimeKind.Utc);
            var saves = new SaveGameService(new FileSaveStorage(dir),
                new SaveOptions { AutosaveIntervalSeconds = 600, ApplyOfflineProgress = true, OfflineCapHours = 24 }, () => now);
            GameManager game = Program.CreateGame(seed);
            game.Start();
            GameManager control = Program.CreateGame(seed);
            control.Start();
            var ui = new CommandCenterModel();
            int tps = game.Config.TicksPerSecond;
            int restarts = 0, restartMatches = 0, purchases = 0, chainOrders = 0, alertsAcknowledged = 0;
            long saveBytes = 0;
            OfflineReport offline = null;
            double boxesBeforeOffline = 0, cyclesBeforeOffline = 0, cyclesAfterOffline = 0;

            for (int minute = 1; minute <= 72 * 60; minute++)
            {
                // El jugador lee los paneles y decide; las mismas órdenes van a la partida de control.
                Decide(game, ui, control, ref purchases, ref chainOrders);
                game.Step(tps);
                if (control != null) control.Step(tps);
                now = now.AddSeconds(1);
                saves.Update(game, 1);
                ui.Radio.Refresh(game.Log);
                if (ui.Radio.HasPendingAlert)
                {
                    ui.Radio.AcknowledgeAlert();
                    alertsAcknowledged++;
                }

                if (minute % (12 * 60) == 0 && minute <= 36 * 60)
                {
                    // Reinicio del proceso: se archiva, se descarta el núcleo y se carga desde disco.
                    saves.Save(game, SaveReason.Shutdown);
                    game.Dispose();
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), new GameConfig());
                    game = load.Game;
                    restarts++;
                    if (game != null && control != null && game.ComputeStateHash() == control.ComputeStateHash()) restartMatches++;
                    saveBytes = Math.Max(saveBytes, new FileInfo(((FileSaveStorage)saves.Storage).PathOf(saves.Options.Slot)).Length);
                    if (game == null) break;
                }

                if (minute == 36 * 60)
                {
                    // Ausencia: el jugador cierra el juego 30 min reales.
                    control.Dispose();
                    control = null;
                    boxesBeforeOffline = game.Context.Counters.Get(ProductionCounters.Boxes);
                    cyclesBeforeOffline = game.Context.Counters.Get(ProductionCounters.ManualCycles);
                    saves.Save(game, SaveReason.Shutdown);
                    game.Dispose();
                    now = now.AddMinutes(30);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), new GameConfig());
                    game = load.Game;
                    offline = load.Offline;
                    cyclesAfterOffline = game.Context.Counters.Get(ProductionCounters.ManualCycles);
                    Line("  " + (offline != null ? offline.Summary : "SIN PARTE DE AUSENCIA"));
                }
            }

            // Coste y memoria de la simulación pura en régimen estable (sin interfaz).
            game.Step(tps * 60);
            long ticks = tps * 600;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            game.Step(ticks);
            watch.Stop();
            double bytesPerTick = (GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / (double)ticks;
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / ticks;

            long uiBefore = GC.GetAllocatedBytesForCurrentThread();
            const int Refreshes = 600;
            for (int i = 0; i < Refreshes; i++)
            {
                ui.Dashboard.Refresh(game);
                ui.Command.Refresh(game);
            }

            double bytesPerRefresh = (GC.GetAllocatedBytesForCurrentThread() - uiBefore) / (double)Refreshes;

            EconomyState eco = game.Context.Services.Get<EconomyState>();
            double boxes = game.Context.Counters.Get(ProductionCounters.Boxes);
            ui.Dashboard.Refresh(game);
            Line(string.Format(CultureInfo.InvariantCulture,
                "72 H DE CAMPAÑA DESDE LA INTERFAZ: {0} CAJAS CERRADAS, {1} CADENAS PEDIDAS, {2} OBRAS, {3} AVISOS ATENDIDOS. {4}",
                boxes, chainOrders, purchases, alertsAcknowledged, ui.Dashboard.ReadinessText));
            Line(string.Format(CultureInfo.InvariantCulture,
                "  REINICIOS DESDE DISCO: {0}, IDÉNTICOS AL CONTROL: {1}. AUTOGUARDADOS: {2}. ARCHIVO MÁX. {3:0.0} KB",
                restarts, restartMatches, saves.SaveCount, saveBytes / 1024.0));
            Line(string.Format(CultureInfo.InvariantCulture,
                "  SIMULACIÓN: {0:0.0} µS/CICLO, {1:0.0} B ASIGNADOS/CICLO. PANEL DE MANDO: {2:0} B/REFRESCO",
                usPerTick, bytesPerTick, bytesPerRefresh));
            Line("  " + ui.Dashboard.StationsText + " · " + ui.Dashboard.BottleneckText);
            Line("  ÚLTIMO PARTE: " + game.Log.Latest.Message);

            report.Check("Fase 1: 72 h jugables desde la interfaz (≥ 20 cajas, obras y prensa 5.56)",
                boxes >= 20 && purchases >= 3 && game.Context.Services.Get<Progression.Unlocks.UnlockState>().IsUnlocked("unl.press.rifle"));
            report.Check("Fase 1: reinicios desde disco cada 12 h idénticos a la partida de control",
                restarts == 3 && restartMatches == 3);
            report.Check("Fase 1: ausencia de 30 min reales computada y la producción avanza fuera de línea",
                offline != null && offline.Ticks == 1800L * tps && cyclesAfterOffline > cyclesBeforeOffline && boxesBeforeOffline > 0);
            // Desde 0.0.56 el archivo va en JSON compacto: el tope baja de 256 KB (con sangría) a 160 KB.
            report.Check("Fase 1: simulación estable (< 100 µs y < 64 B asignados por ciclo; archivo compacto < 160 KB)",
                usPerTick < 100 && bytesPerTick < 64 && saveBytes > 0 && saveBytes < 160 * 1024);
            game.Dispose();
            control?.Dispose();
            try
            {
                Directory.Delete(dir, true);
            }
            catch (IOException)
            {
            }
        }

        /// <summary>
        /// Jugador de la fase 1: mantiene una dotación recogiendo chatarra mientras el patio
        /// tenga hueco, compra obras autorizadas si sobra chatarra y mantiene una cadena abierta
        /// de cajas (el calibre con menos existencias). Solo usa acciones de los modelos de la
        /// interfaz.
        /// </summary>
        private static void Decide(GameManager game, CommandCenterModel ui, GameManager mirror, ref int purchases, ref int chains)
        {
            ui.Command.Refresh(game);
            ui.Dashboard.Refresh(game);
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            Data.Items.ItemId scrapId = eco.Catalog.Require(Data.Items.ItemKeys.Scrap);
            double scrap = eco.Base.Get(scrapId);
            Industry.Manual.ManualStation collector;
            game.Context.Services.Get<Industry.Manual.ManualProductionState>().TryGet("rec.manual.scrap", out collector);
            if (collector.Pending == 0 && eco.Base.FillRatio(scrapId) < 0.6)
            {
                IndustryPanelModel.Order(game, collector.Id, 5);
                if (mirror != null) IndustryPanelModel.Order(mirror, collector.Id, 5);
            }

            foreach (UpgradeRow row in ui.Command.Upgrades)
            {
                if (!row.CanPurchase || scrap < 120) continue;
                CommandPanelModel.Purchase(game, row.Id);
                if (mirror != null) CommandPanelModel.Purchase(mirror, row.Id);
                purchases++;
                break;
            }

            if (game.Context.Services.Get<ChainOrderBook>().Orders.Count > 0) return;
            if (game.Context.Services.Get<Industry.Manual.ManualProductionState>().Stations.Count == 0) return;
            SupplyRow pick = null;
            foreach (SupplyRow row in ui.Dashboard.Supply)
            {
                if (row.CanOrder && (pick == null || row.Stock < pick.Stock)) pick = row;
            }

            if (pick == null || !IdleFeeders(game)) return;
            ProductionDashboardModel.OrderBox(game, pick.BoxKey);
            if (mirror != null) ProductionDashboardModel.OrderBox(mirror, pick.BoxKey);
            chains++;
        }

        /// <summary>Los puestos de subcomponentes están libres (la prensa puede seguir con la caja anterior).</summary>
        private static bool IdleFeeders(GameManager game)
        {
            Industry.Manual.ManualProductionState manual = game.Context.Services.Get<Industry.Manual.ManualProductionState>();
            foreach (Industry.Manual.ManualStation s in manual.Stations)
            {
                string id = s.Id;
                if ((id.Contains(".casing.") || id.Contains(".bullet.") || id.EndsWith(".primer", StringComparison.Ordinal)) && s.Pending > 0) return false;
            }

            return true;
        }
    }
}
