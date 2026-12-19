using System;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Power;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>
        /// 0.0.15: 120 h del plan completo de la fase 2 con jefe de red (prioridades, cuadro de
        /// deslastre, grupos electrógenos según la carga instalada, trasvase de gasóleo) frente al
        /// mismo plan con la red sin gestionar. A las 112 h se vacía el gasóleo de las dos partidas
        /// gestionadas (robo en el perímetro) para medir el deslastre y la recuperación. Mide
        /// disparos y minutos de apagón, la barra prioritaria, la contabilidad de gasóleo, la
        /// continuidad tras guardar a las 90 h y el coste con la red en el bucle.
        /// </summary>
        private static void PowerGrid(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            game.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            GameManager control = Program.CreateGame(seed);
            control.Start();
            var ops = new IndustryOperator(IndustryOperator.PlanUpTo(15)) { MagazineThreshold = 0.5, SaveForMagazine = true };
            var twinOps = new IndustryOperator(IndustryOperator.PlanUpTo(15)) { MagazineThreshold = 0.5, SaveForMagazine = true };
            var controlOps = new IndustryOperator(IndustryOperator.PlanUpTo(15)) { MagazineThreshold = 0.5, SaveForMagazine = true, ManagePower = false };
            int tps = game.Config.TicksPerSecond;
            const int TheftMinute = 112 * 60;
            int unlockMinute = -1, generatorMinute = -1, sheddingMinute = -1, overloadMinute = -1, recoveredMinute = -1;
            int blackoutMinutes = 0, controlBlackoutMinutes = 0, highCutMinutes = 0, fuelOutMinutes = 0, shedMinutesAfterTheft = 0;
            long unpoweredLineMinutes = 0, controlUnpoweredLineMinutes = 0;
            int controlPressCutMinutes = 0, pressCutMinutes = 0;
            double peakDemand = 0, controlPeakDemand = 0;
            bool reloadMatches = false, theftTripped = false;
            long ticksMeasured = 0, allocated = 0;
            double elapsedUs = 0;
            PowerGridState grid = game.Context.Services.Get<PowerGridState>();
            PowerGridState controlGrid = control.Context.Services.Get<PowerGridState>();
            UnlockState unlocks = game.Context.Services.Get<UnlockState>();
            LineState lines = game.Context.Services.Get<LineState>();
            LineState controlLines = control.Context.Services.Get<LineState>();

            for (int minute = 1; minute <= 120 * 60; minute++)
            {
                ops.Decide(game);
                twinOps.Decide(twin);
                controlOps.Decide(control);
                if (minute == TheftMinute)
                {
                    Drain(game);
                    Drain(twin);
                }

                if (minute > 100 * 60 && minute <= 101 * 60)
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

                if (unlockMinute < 0 && unlocks.IsUnlocked(PowerGridState.GridUnlock)) unlockMinute = minute;
                if (generatorMinute < 0 && grid.Generators.Count > 1) generatorMinute = minute;
                if (sheddingMinute < 0 && grid.SheddingInstalled) sheddingMinute = minute;
                if (overloadMinute < 0 && controlGrid.DemandKw > controlGrid.CapacityKw + 1e-9) overloadMinute = minute;
                peakDemand = Math.Max(peakDemand, grid.DemandKw);
                controlPeakDemand = Math.Max(controlPeakDemand, controlGrid.DemandKw);
                if (grid.Tripped) blackoutMinutes++;
                if (controlGrid.Tripped) controlBlackoutMinutes++;
                if (grid.FuelOut) fuelOutMinutes++;
                Count(lines, ref unpoweredLineMinutes, ref pressCutMinutes, ref highCutMinutes);
                int ignored = 0;
                Count(controlLines, ref controlUnpoweredLineMinutes, ref controlPressCutMinutes, ref ignored);
                if (minute >= TheftMinute)
                {
                    if (grid.Tripped) theftTripped = true;
                    if (grid.ShedLines > 0) shedMinutesAfterTheft++;
                    if (recoveredMinute < 0 && minute > TheftMinute && !grid.FuelOut) recoveredMinute = minute;
                }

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

            double fuelUsed = 0, energy = 0;
            foreach (Generator g in grid.Generators)
            {
                fuelUsed += g.FuelUsed;
                energy += g.EnergyKwh;
                Line(g.Callsign + " · " + g.Definition.Name + " · " + (g.Enabled ? "EN SERVICIO" : "PARADO") + " · ENTREGADO " + F(Math.Round(g.EnergyKwh)) + " KWH · GASÓLEO "
                    + F(Math.Round(g.FuelUsed, 1)) + " L");
            }

            double burned = game.Context.Counters.Get(ProductionCounters.FuelBurned);
            double rations = game.Context.Counters.Get(ProductionCounters.FuelRations);
            double rounds = game.Context.Counters.Get(ProductionCounters.Rounds);
            double controlRounds = control.Context.Counters.Get(ProductionCounters.Rounds);
            bool theftLogged = game.Log.FindLatestContaining("GRUPOS ELECTRÓGENOS PARADOS: SIN GASÓLEO").IsValid;
            var model = new PowerModel();
            model.Refresh(game);
            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(game);
            Line("RED AUTORIZADA MIN " + unlockMinute + " · PRIMER GRUPO MIN " + generatorMinute + " · DESLASTRE MIN " + sheddingMinute
                + " · PRIMERA SOBRECARGA DEL CONTROL MIN " + overloadMinute);
            Line("GESTIONADA: " + grid.Trips + " DISPAROS · " + blackoutMinutes + " MIN DE APAGÓN · " + unpoweredLineMinutes + " MINUTOS-LÍNEA SIN ENERGÍA · PRENSAS SIN ENERGÍA "
                + pressCutMinutes + " MIN · PICO " + PowerSystem.Kw(peakDemand) + " SOBRE " + PowerSystem.Kw(grid.InstalledKw));
            Line("SIN GESTIONAR: " + controlGrid.Trips + " DISPAROS · " + controlBlackoutMinutes + " MIN DE APAGÓN · " + controlUnpoweredLineMinutes
                + " MINUTOS-LÍNEA SIN ENERGÍA · PRENSAS SIN ENERGÍA " + controlPressCutMinutes + " MIN · PICO " + PowerSystem.Kw(controlPeakDemand));
            Line("GASÓLEO: QUEMADO " + F(Math.Round(burned, 1)) + " L · " + F(rations) + " CUPOS · " + F(Math.Round(energy)) + " KWH ENTREGADOS · ROBO A LAS 112 H: "
                + fuelOutMinutes + " MIN SIN GASÓLEO · DESLASTRE " + shedMinutesAfterTheft + " MIN · REPUESTO MIN " + recoveredMinute);
            Line("OPERADOR: " + ops.Generators + " GRUPOS · " + ops.PriorityOrders + " ÓRDENES DE PRIORIDAD · " + ops.PowerSavingMinutes + " MIN AHORRANDO PARA GRUPO · OBRAS DE PRODUCCIÓN " + ops.Upgrades);
            Line("CARTUCHOS " + F(rounds) + " FRENTE A " + F(controlRounds) + " SIN GESTIONAR");
            Line(model.SummaryText);
            Line(model.BreakerText);
            Line(model.FuelText);
            Line(dashboard.PowerText);
            double usPerTick = ticksMeasured > 0 ? elapsedUs / ticksMeasured : 0;
            double bytesPerTick = ticksMeasured > 0 ? (double)allocated / ticksMeasured : 0;
            Line("COSTE CON " + lines.Lines.Count + " LÍNEAS Y " + grid.Generators.Count + " FUENTES: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO");

            report.Check("RED: grupos electrógenos y cuadro de deslastre tras la autorización", unlockMinute > 0 && generatorMinute >= unlockMinute && sheddingMinute >= unlockMinute);
            report.Check("RED: sin gestión la sobrecarga abre el disyuntor y apaga líneas", controlGrid.Trips > 0 && controlBlackoutMinutes > 0 && controlPressCutMinutes > 0);
            report.Check("RED: el jefe de red evita los apagones (≤ 1/4 de los minutos-línea sin energía del control)",
                blackoutMinutes <= controlBlackoutMinutes / 4 && unpoweredLineMinutes * 4 <= controlUnpoweredLineMinutes);
            report.Check("RED: la barra ALTA (prensas) nunca pierde la energía", highCutMinutes == 0 && pressCutMinutes == 0);
            report.Check("RED: robo de gasóleo con deslastre sin abrir el disyuntor y reposición en < 1 h",
                theftLogged && fuelOutMinutes > 0 && !theftTripped && recoveredMinute > TheftMinute && recoveredMinute - TheftMinute <= 60);
            report.Check("RED: contabilidad de gasóleo exacta (grupos = contador) y cupos del Alto Mando", Math.Abs(fuelUsed - burned) < 1e-6 && burned > 0 && rations >= 10);
            report.Check("RED: la gestión no resta producción (≥ 95 % de los cartuchos del control)", rounds >= 0.95 * controlRounds);
            report.Check("RED: guardado a las 90 h idéntico a la partida gemela al cierre", reloadMatches && twin.ComputeStateHash() == game.ComputeStateHash());
            report.Check("RED: coste estable (< 50 µs y < 64 B por ciclo)", usPerTick < 50 && bytesPerTick < 64);
            game.Dispose();
            twin.Dispose();
            control.Dispose();
        }

        private static void Drain(GameManager game)
        {
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            eco.Base.SetAmount(eco.Catalog.Require(ItemKeys.Fuel), 0);
            game.Log.Flash(LogChannel.Logistics, "PUESTO DE GUARDIA", "ROBO DE COMBUSTIBLE EN EL PARQUE DE TANQUES: DEPÓSITO DE GASÓLEO VACIADO");
        }

        private static void Count(LineState lines, ref long unpowered, ref int pressCut, ref int highCut)
        {
            bool press = false, high = false;
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                ProductionLine l = lines.Lines[i];
                if (l.Powered) continue;
                unpowered++;
                if (l.Definition.Id == "line.press") press = true;
                if (l.Priority == PowerPriority.High) high = true;
            }

            if (press) pressCut++;
            if (high) highCut++;
        }
    }
}
