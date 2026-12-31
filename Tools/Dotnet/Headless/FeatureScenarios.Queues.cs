using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Lines;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>
        /// Plan del operador con los niveles de la planta de explosivos por encima de la reserva de amortización de
        /// la orden de cola que los consume (0.0.86): 12 cabezas de guerra y 12 motores (10 ciclos de la planta para
        /// la AT), 15 cohetes y 20 granadas (5 ciclos de la empaquetadora). Con los niveles del plan general (9, 9, 12
        /// y 16) la orden no vigente no reúne nunca su reserva: la cola se queda en una sola orden, mientras la
        /// alternancia manual cambia con tres ciclos. Las dos partidas del banco usan el mismo plan.
        /// </summary>
        private static List<PlannedLine> QueueLevels(List<PlannedLine> plan)
        {
            var result = new List<PlannedLine>(plan.Count);
            foreach (PlannedLine p in plan)
            {
                PlannedLine q = p;
                if (p.Type == "line.explosives" && (p.Recipe == "rec.auto.warhead" || p.Recipe == "rec.auto.rocket.motor"))
                {
                    q = new PlannedLine(p.Type, p.Recipe, 12);
                }
                else if (p.Type == "line.explosives" && p.Recipe == "rec.auto.at")
                {
                    q = new PlannedLine(p.Type, p.Recipe, 15, p.Alternate, 20);
                }

                if (!ReferenceEquals(q, p))
                {
                    q.DynamicCap = p.DynamicCap;
                    q.TargetFraction = p.TargetFraction;
                    q.Recovered = p.Recovered;
                    q.Extra = p.Extra;
                    q.ExtraTarget = p.ExtraTarget;
                    q.OnFuelDemand = p.OnFuelDemand;
                }

                result.Add(q);
            }

            return result;
        }

        /// <summary>
        /// 0.0.17: 120 h del plan completo de la fase 2 con convoy de requisa horario. Las líneas
        /// con utillaje alternativo (empaquetadora de 7.62/12.7, planta de cohetes/granadas,
        /// empaquetadora de AT/81 mm) trabajan con cola de fabricación de dos órdenes frente al
        /// mismo plan con el operador cambiando el utillaje a mano. A las 100 h el Alto Mando ordena
        /// un lote de 2000 fulminantes en cabeza de la cola de la prensa de 9 mm (PRN-1), que
        /// vuelve después a su utillaje permanente. Mide órdenes de utillaje, cambios automáticos,
        /// producción, el lote, la contabilidad de la cola, la continuidad tras guardar a las 90 h y el coste.
        /// </summary>
        private static void ProductionQueues(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            game.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            GameManager control = Program.CreateGame(seed);
            control.Start();
            var ops = new IndustryOperator(QueueLevels(IndustryOperator.PlanUpTo(15))) { MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true };
            var twinOps = new IndustryOperator(QueueLevels(IndustryOperator.PlanUpTo(15))) { MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true };
            var controlOps = new IndustryOperator(QueueLevels(IndustryOperator.PlanUpTo(15))) { MagazineThreshold = 0.5, SaveForMagazine = true };
            int tps = game.Config.TicksPerSecond;
            const int LotMinute = 100 * 60;
            const double LotSize = 2000;
            double boxes = 0, controlBoxes = 0;
            bool reloadMatches = false, lotQueued = false, lotRestored = false;
            int lotDoneMinute = -1;
            double lotDelivered = 0, primersBefore = 0;
            long ticksMeasured = 0, allocated = 0;
            double elapsedUs = 0;
            LineState lines = game.Context.Services.Get<LineState>();
            ProductionLine primerLine = null;
            QueueEntry lotEntry = null;

            for (int minute = 1; minute <= 120 * 60; minute++)
            {
                ops.Decide(game);
                twinOps.Decide(twin);
                controlOps.Decide(control);
                if (minute % 60 == 0)
                {
                    boxes += Requisition(game);
                    Requisition(twin);
                    controlBoxes += Requisition(control);
                    foreach (GameManager g in new[] { game, twin, control }) SupplyFront(g);
                }

                if (minute == LotMinute && lines.TryGet("line.press#1", out primerLine))
                {
                    // Orden del Alto Mando en cabeza de cola: la prensa de 9 mm fabrica el lote de fulminantes y vuelve a lo suyo.
                    game.Enqueue(new QueueOrderCommand(primerLine.Key, "rec.auto.primer", QueueMode.Lot, LotSize, 0));
                    twin.Enqueue(new QueueOrderCommand(primerLine.Key, "rec.auto.primer", QueueMode.Lot, LotSize, 0));
                    lotQueued = true;
                    primersBefore = primerLine.Produced;
                }

                // 0.0.86: el centro de convoyes abre con la primera línea; desde el enlace, los partes periódicos de la cadena
                // logística (cada 10 min, cada hora, cada 24 h) entran en la medición: se mide la media de 6 h, no una hora suelta.
                if (minute > 101 * 60 && minute <= 107 * 60)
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

                if (lotQueued && lotEntry == null && primerLine.HasQueue) lotEntry = primerLine.Queue[0];
                if (lotEntry != null && lotDoneMinute < 0 && primerLine.LotsCompleted > 0)
                {
                    lotDoneMinute = minute;
                    lotDelivered = lotEntry.Delivered;
                }

                if (lotDoneMinute > 0 && !lotRestored && primerLine.Recipe.Id == "rec.auto.press.9mm" && primerLine.StandingRecipe == null && primerLine.IsProducing) lotRestored = true;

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

            int queued = 0;
            long switches = 0;
            int lots = 0;
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                ProductionLine l = lines.Lines[i];
                switches += l.QueueSwitches;
                lots += l.LotsCompleted;
                if (!l.HasQueue) continue;
                queued++;
                var sb = new System.Text.StringBuilder(l.Callsign + " · " + l.Definition.Name + " · " + l.QueueSwitches + " CAMBIOS:");
                for (int k = 0; k < l.Queue.Count; k++)
                {
                    sb.Append(k == l.QueueActive ? " ▸" : "  ").Append(LineQueue.Describe(l.Queue[k], game.Context.Services.Get<EconomyState>().Catalog));
                }

                Line(sb.ToString());
            }

            double counterSwitches = game.Context.Counters.Get(ProductionCounters.QueueSwitches);
            double counterLots = game.Context.Counters.Get(ProductionCounters.QueueLots);
            double retools = game.Context.Counters.Get(ProductionCounters.LineRetools);
            double controlRetools = control.Context.Counters.Get(ProductionCounters.LineRetools);
            double rounds = game.Context.Counters.Get(ProductionCounters.Rounds);
            double controlRounds = control.Context.Counters.Get(ProductionCounters.Rounds);
            var model = new LinesModel();
            model.Refresh(game);
            string queueLine = string.Empty, rowText = string.Empty;
            for (int i = 0; i < model.Cards.Count; i++)
            {
                if (!model.Cards[i].HasQueue) continue;
                queueLine = model.Cards[i].QueueLine;
                rowText = model.Cards[i].QueueRows[0].Text + " · " + model.Cards[i].QueueRows[0].StateText;
                break;
            }

            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(game);
            Line("CON COLAS: " + queued + " LÍNEAS CON COLA · " + ops.QueueOrders + " ÓRDENES DE FABRICACIÓN · " + ops.Retools + " ÓRDENES DE UTILLAJE DEL OPERADOR · "
                + switches + " CAMBIOS AUTOMÁTICOS · " + F(retools) + " CAMBIOS DE UTILLAJE EN TOTAL · " + F(boxes) + " CAJAS REQUISADAS · " + F(rounds) + " CARTUCHOS");
            Line("ALTERNANCIA MANUAL: " + controlOps.Retools + " ÓRDENES DE UTILLAJE DEL OPERADOR · " + F(controlRetools) + " CAMBIOS DE UTILLAJE · " + F(controlBoxes)
                + " CAJAS REQUISADAS · " + F(controlRounds) + " CARTUCHOS");
            Line("LOTE DEL ALTO MANDO A LAS 100 H: " + F(LotSize) + " FULMINANTES EN PRN-1 · CUMPLIDO MIN " + lotDoneMinute + " (" + (lotDoneMinute > 0 ? lotDoneMinute - LotMinute : -1)
                + " MIN) · ENTREGADO " + F(lotDelivered) + " · VUELTA A LA PRENSA DE 9MM " + (lotRestored ? "SÍ" : "NO") + " · PRODUCCIÓN DE PRN-1 DESDE EL LOTE "
                + F(primerLine != null ? primerLine.Produced - primersBefore : 0));
            Line(queueLine);
            Line(rowText);
            Line(dashboard.LinesText);
            double usPerTick = ticksMeasured > 0 ? elapsedUs / ticksMeasured : 0;
            double bytesPerTick = ticksMeasured > 0 ? (double)allocated / ticksMeasured : 0;
            Line("COSTE CON " + lines.Lines.Count + " LÍNEAS Y " + queued + " COLAS: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO");

            report.Check("COLAS: las líneas con alternativa operan con cola sin órdenes de utillaje del operador", queued >= 3 && ops.Retools == 0 && switches > 0 && controlOps.Retools > 0);
            // 0.0.51: con la chatarra de ZI sostenido la alternancia del operador requisa algo más de cajas a demanda;
            // la cola se exige al 95 % en cajas y al 97 % en cartuchos.
            report.Check("COLAS: la cola rinde como la alternancia del operador (≥ 95 % de cajas requisadas y ≥ 97 % de cartuchos)",
                boxes >= 0.95 * controlBoxes && rounds >= 0.97 * controlRounds);
            report.Check("COLAS: lote del Alto Mando exacto en cabeza de cola (< 3 h) y vuelta al utillaje permanente",
                lotDoneMinute > 0 && lotDoneMinute - LotMinute <= 180 && Math.Abs(lotDelivered - LotSize) < 1e-6 && lotRestored);
            report.Check("COLAS: contabilidad exacta (contadores = suma de líneas)", Math.Abs(counterSwitches - switches) < 1e-9 && Math.Abs(counterLots - lots) < 1e-9 && lots == 1);
            report.Check("COLAS: ficha y tablero muestran la cola", queueLine.StartsWith("COLA ", StringComparison.Ordinal) && rowText.StartsWith("1 · ", StringComparison.Ordinal)
                && dashboard.LinesText.Contains("COLAS EN"));
            report.Check("COLAS: guardado a las 90 h idéntico a la partida gemela al cierre", reloadMatches && twin.ComputeStateHash() == game.ComputeStateHash());
            report.Check("COLAS: coste estable (< 50 µs y < 64 B por ciclo)", usPerTick < 50 && bytesPerTick < 64);
            game.Dispose();
            twin.Dispose();
            control.Dispose();
        }
    }
}
