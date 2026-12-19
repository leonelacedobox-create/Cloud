using System;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Manual;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>
        /// 0.0.12: 72 h con el plan de fundición y refinería frente a un control con solo las
        /// líneas de 0.0.11. Mide el tercer día (cartuchos, ciclos manuales necesarios), el
        /// origen del latón, el precalentamiento de hornos, la continuidad tras guardar a las 36 h
        /// y el coste por ciclo.
        /// </summary>
        private static void FoundryAndRefinery(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            game.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            GameManager control = Program.CreateGame(seed);
            control.Start();
            var ops = new IndustryOperator(IndustryOperator.PlanUpTo(12));
            var twinOps = new IndustryOperator(IndustryOperator.PlanUpTo(12));
            var controlOps = new IndustryOperator(IndustryOperator.PlanUpTo(11));
            int tps = game.Config.TicksPerSecond;
            int foundryMinute = -1, refineryMinute = -1, warmupMinutes = 0;
            double rounds48 = 0, control48 = 0, manual48 = 0, controlManual48 = 0;
            bool reloadMatches = false;
            long ticksMeasured = 0, allocated = 0;
            double elapsedUs = 0;

            for (int minute = 1; minute <= 72 * 60; minute++)
            {
                ops.Decide(game);
                twinOps.Decide(twin);
                controlOps.Decide(control);
                if (minute > 60 * 60 && minute <= 61 * 60)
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
                if (foundryMinute < 0 && lines.CountOf("line.foundry") > 0) foundryMinute = minute;
                if (refineryMinute < 0 && lines.CountOf("line.refinery") > 0) refineryMinute = minute;
                foreach (ProductionLine l in lines.Lines)
                {
                    if (l.WarmingUp && l.Running && l.Enabled)
                    {
                        warmupMinutes++;
                        break;
                    }
                }

                if (minute == 36 * 60)
                {
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    reloadMatches = load.Status == LoadStatus.Loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    twin.Dispose();
                    twin = load.Game;
                }

                if (minute == 48 * 60)
                {
                    rounds48 = game.Context.Counters.Get(ProductionCounters.Rounds);
                    control48 = control.Context.Counters.Get(ProductionCounters.Rounds);
                    manual48 = game.Context.Counters.Get(ProductionCounters.ManualCycles);
                    controlManual48 = control.Context.Counters.Get(ProductionCounters.ManualCycles);
                }
            }

            double day3 = game.Context.Counters.Get(ProductionCounters.Rounds) - rounds48;
            double controlDay3 = control.Context.Counters.Get(ProductionCounters.Rounds) - control48;
            double manualDay3 = game.Context.Counters.Get(ProductionCounters.ManualCycles) - manual48;
            double controlManualDay3 = control.Context.Counters.Get(ProductionCounters.ManualCycles) - controlManual48;
            LineState final = game.Context.Services.Get<LineState>();
            double furnaceBrass = 0, manualBrass = 0, salvageScrap = 0;
            bool hotAtEnd = true;
            foreach (ProductionLine l in final.Lines)
            {
                Line(l.Callsign + " · " + l.Recipe.Name + " · " + l.Machines + " MÁQ. · " + l.CyclesCompleted + " CICLOS · ENTREGADO " + F(l.Produced)
                    + " · " + LinesModel.StatusText(l));
                if (l.Recipe.Id == "rec.auto.smelt.brass") furnaceBrass += l.Produced;
                if (l.Recipe.Id == "rec.auto.salvage") salvageScrap += l.Produced;
                if (l.Definition.HasHeat && l.IsProducing && l.WarmingUp) hotAtEnd = false;
            }

            ManualStation smelter;
            game.Context.Services.Get<ManualProductionState>().TryGet("rec.manual.smelt.brass", out smelter);
            manualBrass = smelter.CyclesCompleted * 3;
            Line("FUNDICIÓN MIN " + foundryMinute + " · REFINERÍA MIN " + refineryMinute + " · MINUTOS DE PRECALENTAMIENTO " + warmupMinutes);
            Line("TERCER DÍA: CARTUCHOS " + F(day3) + " FRENTE A " + F(controlDay3) + " · CICLOS MANUALES " + F(manualDay3) + " FRENTE A " + F(controlManualDay3));
            Line("LATÓN: HORNOS " + F(furnaceBrass) + " KG · FUNDICIÓN MANUAL " + F(manualBrass) + " KG · CHATARRA DE DESGUACE " + F(salvageScrap) + " KG");
            Line("OBRAS DE LÍNEA " + ops.Builds + " · MÁQUINAS " + ops.Expansions + " · OBRAS DE PRODUCCIÓN " + ops.Upgrades + " · OBRAS DE ALMACÉN " + ops.StorageWorks
                + " · CAJAS " + F(game.Context.Counters.Get(ProductionCounters.Boxes)) + " FRENTE A " + F(control.Context.Counters.Get(ProductionCounters.Boxes)));
            double usPerTick = ticksMeasured > 0 ? elapsedUs / ticksMeasured : 0;
            double bytesPerTick = ticksMeasured > 0 ? (double)allocated / ticksMeasured : 0;
            Line("COSTE CON " + final.Lines.Count + " LÍNEAS: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO");

            report.Check("FUNDICIÓN: fundición y refinería construidas tras su autorización", foundryMinute > 0 && refineryMinute > foundryMinute);
            report.Check("FUNDICIÓN: los hornos arrancan en frío y alcanzan régimen", warmupMinutes > 0 && hotAtEnd);
            report.Check("FUNDICIÓN: los hornos funden más latón que el puesto manual", furnaceBrass > manualBrass);
            report.Check("FUNDICIÓN: el tercer día fabrica al menos ×1,5 cartuchos que el control de 0.0.11", day3 >= 1.5 * Math.Max(1, controlDay3));
            report.Check("FUNDICIÓN: la materia prima automática libera a la dotación (menos ciclos manuales)", manualDay3 < controlManualDay3);
            report.Check("FUNDICIÓN: guardado a las 36 h idéntico a la partida gemela al cierre", reloadMatches && twin.ComputeStateHash() == game.ComputeStateHash());
            report.Check("FUNDICIÓN: coste estable (< 50 µs y < 64 B por ciclo)", usPerTick < 50 && bytesPerTick < 64);
            game.Dispose();
            twin.Dispose();
            control.Dispose();
        }
    }
}
