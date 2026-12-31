using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Events;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Recycling;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>
        /// 0.0.18: 120 h del plan completo de la fase 2 con colas y convoy de requisa horario. La
        /// partida con programa de recuperación acepta las remesas de vainas servidas mientras el
        /// patio de acopio tiene sitio, levanta la línea de reciclaje (cola de vaina ligera, de
        /// fusil y pesada con tope de existencias) y pone en cabeza de cola de las prensas el
        /// utillaje con vaina recuperada; el control suspende las remesas en cuanto llega la
        /// autorización. Mide remesas, pérdidas, vainas recalibradas, cartuchos con vaina
        /// recuperada, latón recuperado y fundido, producción por calibre, la continuidad tras
        /// guardar a las 90 h y el coste.
        /// </summary>
        private static void CasingRecycling(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            game.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            GameManager control = Program.CreateGame(seed);
            control.Start();
            var ops = new IndustryOperator(IndustryOperator.PlanUpTo(18)) { MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true, Recycle = true };
            var twinOps = new IndustryOperator(IndustryOperator.PlanUpTo(18)) { MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true, Recycle = true };
            var controlOps = new IndustryOperator(IndustryOperator.PlanUpTo(18)) { MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true };
            int tps = game.Config.TicksPerSecond;
            double boxes = 0, controlBoxes = 0, recoveredRounds = 0, smelted = 0, controlSmelted = 0;
            game.Context.Events.Subscribe<ProductionCompleted>(e =>
            {
                if (e.SourceId.EndsWith(".rc", StringComparison.Ordinal)) recoveredRounds += e.Amount;
                if (e.SourceId == "rec.auto.smelt.brass") smelted += e.Amount;
            });
            control.Context.Events.Subscribe<ProductionCompleted>(e =>
            {
                if (e.SourceId == "rec.auto.smelt.brass") controlSmelted += e.Amount;
            });
            var byType = new Dictionary<string, double>();
            var controlByType = new Dictionary<string, double>();
            bool reloadMatches = false;
            int unlockMinute = -1;
            long ticksMeasured = 0, allocated = 0;
            double elapsedUs = 0, peakSpentKg = 0;
            RecyclingState recycling = game.Context.Services.Get<RecyclingState>();
            RecyclingState controlRecycling = control.Context.Services.Get<RecyclingState>();
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            UnlockState unlocks = game.Context.Services.Get<UnlockState>();

            for (int minute = 1; minute <= 120 * 60; minute++)
            {
                ops.Decide(game);
                twinOps.Decide(twin);
                controlOps.Decide(control);
                if (minute % 60 == 0)
                {
                    Tally(game, byType);
                    Tally(control, controlByType);
                    boxes += Requisition(game);
                    Requisition(twin);
                    controlBoxes += Requisition(control);
                    foreach (GameManager g in new[] { game, twin, control }) SupplyFront(g);
                }

                // 0.0.86: el centro de convoyes abre con la primera línea; desde el enlace, los partes periódicos de la cadena
                // logística (cada 10 min, cada hora, cada 24 h) entran en la medición: se mide la media de 6 h, no una hora suelta.
                if (minute > 111 * 60 && minute <= 117 * 60)
                {
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    game.Step(tps);
                    sw.Stop();
                    elapsedUs += sw.Elapsed.TotalMilliseconds * 1000.0;
                    allocated += GC.GetAllocatedBytesForCurrentThread() - before;
                    ticksMeasured += tps;
                }
                else
                {
                    game.Step(tps);
                }

                twin.Step(tps);
                control.Step(tps);
                if (unlockMinute < 0 && unlocks.IsUnlocked(RecyclingState.Unlock)) unlockMinute = minute;
                double spentKg = 0;
                for (int i = 0; i < recycling.SpentCount; i++)
                {
                    ItemId item = recycling.SpentItem(i);
                    spentKg += eco.Base.Get(item) * eco.Catalog[item].UnitMassKg;
                }

                peakSpentKg = Math.Max(peakSpentKg, spentKg);

                if (minute == 90 * 60)
                {
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    reloadMatches = load.Status == LoadStatus.Loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    twin.Dispose();
                    twin = load.Game;
                }
            }

            LineState lines = game.Context.Services.Get<LineState>();
            ProductionLine recyclingLine = null;
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                ProductionLine l = lines.Lines[i];
                if (l.Definition.Id == "line.recycling") recyclingLine = l;
                bool recoveredQueue = l.HasQueue && l.Queue.Count > 0 && l.Queue[0].Recipe.Id.EndsWith(".rc", StringComparison.Ordinal);
                if (l.Definition.Id != "line.recycling" && !recoveredQueue) continue;
                var sb = new StringBuilder(l.Callsign + " · " + l.Definition.Name + " · " + l.QueueSwitches + " CAMBIOS:");
                for (int k = 0; k < l.Queue.Count; k++)
                {
                    sb.Append(k == l.QueueActive ? " ▸" : "  ").Append(l.Queue[k].Recipe.ShortLabel ?? l.Queue[k].Recipe.Name).Append(' ').Append(LineQueue.Describe(l.Queue[k], eco.Catalog));
                }

                Line(sb.ToString());
            }

            bool controlHasLine = control.Context.Services.Get<LineState>().CountOf("line.recycling") > 0;
            double reconditioned = game.Context.Counters.Get(ProductionCounters.Reconditioned);
            double brassRecovered = game.Context.Counters.Get(ProductionCounters.BrassRecovered);
            double received = game.Context.Counters.Get(ProductionCounters.SpentReceived);
            double lost = game.Context.Counters.Get(ProductionCounters.SpentLost);
            double rounds = game.Context.Counters.Get(ProductionCounters.Rounds);
            double controlRounds = control.Context.Counters.Get(ProductionCounters.Rounds);
            double scrapCollected = game.Context.Counters.Get(ProductionCounters.ScrapCollected);
            double controlScrap = control.Context.Counters.Get(ProductionCounters.ScrapCollected);
            int expectedRemesas = unlockMinute > 0 ? (120 * 60 - unlockMinute) / 480 : 0;
            double remesaReceived = 0;
            for (int n = 0; n < recycling.Remesas; n++)
            {
                double f = RecyclingState.IntensityOf(n);
                for (int i = 0; i < recycling.SpentCount; i++) remesaReceived += Math.Floor(recycling.BaseAmount(i) * f + 1e-9);
            }

            // Lo que no viene de remesas (sin enlace ni pérdidas en este escenario) sale del banco de pruebas.
            double benchCasings = received + lost - remesaReceived;
            var mix = new StringBuilder("CAJAS POR CALIBRE (RECICLAJE/CONTROL):");
            foreach (KeyValuePair<string, double> kv in byType)
            {
                double c;
                controlByType.TryGetValue(kv.Key, out c);
                if (kv.Value + c > 0) mix.Append(' ').Append(kv.Key).Append(' ').Append(F(kv.Value)).Append('/').Append(F(c));
            }

            var model = new RecyclingModel();
            model.Refresh(game);
            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(game);
            Line("PROGRAMA AUTORIZADO EN EL MIN " + unlockMinute + " · " + recycling.Remesas + " REMESAS RECIBIDAS · " + recycling.Withheld + " RETENIDAS POR PATIO CARGADO ("
                + expectedRemesas + " PREVISTAS) · " + F(received) + " VAINAS AL PATIO · " + F(lost) + " PERDIDAS · " + F(benchCasings) + " DEL BANCO DE PRUEBAS · PICO EN PATIO "
                + peakSpentKg.ToString("0.0", CultureInfo.InvariantCulture) + " KG");
            Line("RECICLAJE: " + F(reconditioned) + " VAINAS RECALIBRADAS · " + F(recoveredRounds) + " CARTUCHOS CON VAINA RECUPERADA · "
                + brassRecovered.ToString("0.0", CultureInfo.InvariantCulture) + " KG DE LATÓN RECUPERADO · " + smelted.ToString("0", CultureInfo.InvariantCulture) + " KG FUNDIDOS · "
                + F(boxes) + " CAJAS REQUISADAS · " + F(rounds) + " CARTUCHOS · " + F(scrapCollected) + " KG DE CHATARRA RECOGIDA · " + ops.RemesaOrders + " ÓRDENES DE REMESA · LÍNEA "
                + (recyclingLine != null ? recyclingLine.Callsign + " " + recyclingLine.Machines + " MÁQ." : "SIN CONSTRUIR"));
            Line("CONTROL (REMESAS SUSPENDIDAS): " + controlRecycling.Withheld + " REMESAS RETENIDAS · " + controlRecycling.Remesas + " RECIBIDAS · LÍNEA DE RECICLAJE "
                + (controlHasLine ? "SÍ" : "NO") + " · " + controlSmelted.ToString("0", CultureInfo.InvariantCulture) + " KG FUNDIDOS · " + F(controlBoxes) + " CAJAS REQUISADAS · "
                + F(controlRounds) + " CARTUCHOS · " + F(controlScrap) + " KG DE CHATARRA RECOGIDA");
            Line(mix.ToString());
            Line(model.NextText);
            Line(model.YardText);
            Line(model.YieldText);
            Line(dashboard.RecyclingText);
            double usPerTick = ticksMeasured > 0 ? elapsedUs / ticksMeasured : 0;
            double bytesPerTick = ticksMeasured > 0 ? (double)allocated / ticksMeasured : 0;
            Line("COSTE CON " + lines.Lines.Count + " LÍNEAS Y PROGRAMA DE RECICLAJE: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO");

            report.Check("RECICLAJE: una remesa cada 8 h desde la autorización (recibida o retenida por orden) y pérdidas por patio lleno < 5 %",
                unlockMinute > 0 && recycling.Remesas + recycling.Withheld >= expectedRemesas && recycling.Remesas > recycling.Withheld && lost < 0.05 * (received + lost));
            report.Check("RECICLAJE: la línea recalibra las remesas y las prensas cargan vaina recuperada en cabeza de cola",
                recyclingLine != null && reconditioned > 0.5 * remesaReceived && recoveredRounds > 0.5 * reconditioned);
            // 0.0.51: con la chatarra de ZI sostenido el control funde más chatarra y el latón deja de limitarlo: el
            // reciclaje se mide a la par en cartuchos (≥ 97 %) con un 20 % menos de latón fundido, y su inversión con
            // un margen del 8 % de las cajas.
            report.Check("RECICLAJE: los cartuchos del control (≥ 97 %) con un 20 % menos de latón fundido",
                rounds >= 0.97 * controlRounds && brassRecovered > 0 && smelted <= 0.8 * controlSmelted);
            report.Check("RECICLAJE: la inversión (línea, patio de acopio, cambios de utillaje) no cuesta más del 8 % de las cajas requisadas", boxes >= 0.92 * controlBoxes);
            report.Check("RECICLAJE: el control suspende las remesas (retenidas, ninguna recibida, sin línea de reciclaje)",
                controlRecycling.Remesas == 0 && controlRecycling.Withheld > 0 && !controlHasLine);
            report.Check("RECICLAJE: el banco de pruebas devuelve vainas al patio", benchCasings > 0);
            report.Check("RECICLAJE: panel y tablero muestran el programa", model.Visible && model.YardText.Length > 0
                && model.NextText.Length > 0 && dashboard.RecyclingText.StartsWith("RECICLAJE: ", StringComparison.Ordinal));
            report.Check("RECICLAJE: guardado a las 90 h idéntico a la partida gemela al cierre", reloadMatches && twin.ComputeStateHash() == game.ComputeStateHash());
            report.Check("RECICLAJE: coste estable (< 50 µs y < 64 B por ciclo)", usPerTick < 50 && bytesPerTick < 64);
            game.Dispose();
            twin.Dispose();
            control.Dispose();
        }

        /// <summary>Suma a <paramref name="tally"/> las cajas en base por abreviatura (antes de la requisa).</summary>
        private static void Tally(GameManager game, Dictionary<string, double> tally)
        {
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            for (int i = 0; i < eco.Catalog.Count; i++)
            {
                ItemDefinition item = eco.Catalog[i];
                if (item.Category != ItemCategory.Supply) continue;
                double v;
                tally.TryGetValue(item.Abbreviation, out v);
                tally[item.Abbreviation] = v + eco.Base.Get(eco.Catalog.Require(item.Id));
            }
        }
    }
}
