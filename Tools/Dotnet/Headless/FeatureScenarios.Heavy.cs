using System;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Events;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Lines;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>
        /// 0.0.13: 96 h con el plan de calibre pesado (eslabones, prensa de 7.62, encintado y
        /// 12.7) frente a un control con el plan de 0.0.12. Mide la autorización y la obra de las
        /// líneas pesadas, las cajas de 7.62 y 12.7 cerradas, la contabilidad exacta del banco de
        /// pruebas, la continuidad tras guardar a las 60 h y el coste por ciclo con diez líneas.
        /// </summary>
        private static void HeavyLines(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            game.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            GameManager control = Program.CreateGame(seed);
            control.Start();
            var ops = new IndustryOperator(IndustryOperator.PlanUpTo(13));
            var twinOps = new IndustryOperator(IndustryOperator.PlanUpTo(13));
            var controlOps = new IndustryOperator(IndustryOperator.PlanUpTo(12));
            int tps = game.Config.TicksPerSecond;
            int unlockMinute = -1, heavyMinute = -1, unlock127Minute = -1, heavy127Minute = -1;
            bool reloadMatches = false;
            long ticksMeasured = 0, allocated = 0;
            double elapsedUs = 0;
            UnlockState unlocks = game.Context.Services.Get<UnlockState>();
            double box762 = 0, box127 = 0;
            game.Context.Events.Subscribe<ProductionCompleted>(e =>
            {
                if (e.ItemKey == ItemKeys.Box762) box762 += e.Amount;
                else if (e.ItemKey == ItemKeys.Box127) box127 += e.Amount;
            });

            for (int minute = 1; minute <= 96 * 60; minute++)
            {
                ops.Decide(game);
                twinOps.Decide(twin);
                controlOps.Decide(control);
                if (minute % 60 == 0)
                {
                    foreach (GameManager g in new[] { game, twin, control }) SupplyFront(g);
                }

                // 0.0.86: el centro de convoyes abre con la primera línea; desde el enlace, los partes periódicos de la cadena
                // logística (cada 10 min, cada hora, cada 24 h) entran en la medición: se mide la media de 6 h, no una hora suelta.
                if (minute > 90 * 60 && minute <= 96 * 60)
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

                LineState lines = game.Context.Services.Get<LineState>();
                if (unlockMinute < 0 && unlocks.IsUnlocked("unl.lines.heavy")) unlockMinute = minute;
                if (unlock127Minute < 0 && unlocks.IsUnlocked("unl.press.127")) unlock127Minute = minute;
                if (heavyMinute < 0 && lines.CountOf("line.heavy") > 0) heavyMinute = minute;
                if (heavy127Minute < 0 && IndustryOperator.Produces(lines, "rec.auto.press.127")) heavy127Minute = minute;

                if (minute == 60 * 60)
                {
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    reloadMatches = load.Status == LoadStatus.Loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    twin.Dispose();
                    twin = load.Game;
                }
            }

            LineState final = game.Context.Services.Get<LineState>();
            bool exactProof = true;
            double heavyRounds = 0, rejected = 0, heavyBatches = 0;
            foreach (ProductionLine l in final.Lines)
            {
                Line(l.Callsign + " · " + l.Recipe.Name + " · " + l.Machines + " MÁQ. · " + l.CyclesCompleted + " CICLOS · ENTREGADO " + F(l.Produced)
                    + " · " + LinesModel.StatusText(l));
                if (l.Definition.RejectRate <= 0) continue;
                double perMachine = l.Recipe.Outputs[0].Amount;
                double lot = l.MachineCycles * perMachine;
                heavyBatches += lot;
                heavyRounds += l.Produced;
                rejected += l.Rejected;
                if (Math.Abs(l.Produced + l.Rejected + l.Spilled - lot) > 1e-6) exactProof = false;
            }

            EconomyState eco = game.Context.Services.Get<EconomyState>();
            double rejectPct = heavyBatches > 0 ? 100.0 * rejected / heavyBatches : 0;
            double rounds = game.Context.Counters.Get(ProductionCounters.Rounds);
            double controlRounds = control.Context.Counters.Get(ProductionCounters.Rounds);
            Line("AUTORIZACIÓN PESADO MIN " + unlockMinute + " · OBRA MIN " + heavyMinute + " · 12.7 AUTORIZADO MIN " + unlock127Minute + " · EN PRENSA MIN " + heavy127Minute);
            Line("CAJAS ENCINTADAS: 7.62 " + F(box762) + " · 12.7 " + F(box127) + " · EN BASE " + F(eco.Base.Get(eco.Catalog.Require(ItemKeys.Box762))) + " / "
                + F(eco.Base.Get(eco.Catalog.Require(ItemKeys.Box127))) + " · CAMBIOS DE UTILLAJE " + ops.Retools);
            Line("BANCO DE PRUEBAS: " + F(heavyRounds) + " ACEPTADOS · " + F(rejected) + " RECHAZADOS (" + rejectPct.ToString("0.00", CultureInfo.InvariantCulture)
                + "%)");
            Line("CARTUCHOS TOTALES " + F(rounds) + " FRENTE A " + F(controlRounds) + " · OBRAS " + ops.Builds + " · MÁQUINAS " + ops.Expansions + " · OBRAS DE PRODUCCIÓN " + ops.Upgrades);
            double usPerTick = ticksMeasured > 0 ? elapsedUs / ticksMeasured : 0;
            double bytesPerTick = ticksMeasured > 0 ? (double)allocated / ticksMeasured : 0;
            Line("COSTE CON " + final.Lines.Count + " LÍNEAS: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO");

            report.Check("PESADO: línea de calibre pesado construida tras la autorización", unlockMinute > 0 && heavyMinute >= unlockMinute);
            report.Check("PESADO: 12.7 autorizado después del 7.62 y prensado", unlock127Minute > unlockMinute && heavy127Minute >= unlock127Minute);
            report.Check("PESADO: cajas de 7.62 y 12.7 encintadas", box762 >= 10 && box127 >= 1);
            report.Check("PESADO: banco de pruebas exacto (aceptados + rechazados + merma = lote)", exactProof && rejected > 0);
            report.Check("PESADO: rechazo dentro de tasa nominal (≤ 3%)", rejectPct > 0 && rejectPct <= 3.0 + 1e-9);
            report.Check("PESADO: el plan pesado no hunde la producción ligera (≥ 80% del control)", rounds >= 0.8 * controlRounds);
            report.Check("PESADO: guardado a las 60 h idéntico a la partida gemela al cierre", reloadMatches && twin.ComputeStateHash() == game.ComputeStateHash());
            report.Check("PESADO: coste estable (< 50 µs y < 64 B por ciclo)", usPerTick < 50 && bytesPerTick < 64);
            game.Dispose();
            twin.Dispose();
            control.Dispose();
        }
    }
}
