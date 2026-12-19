using System;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Core.Events;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Fuel;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Power;
using Retaguardia.Industry.Workshop;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int WorkshopHours = 336;

        /// <summary>
        /// 0.0.23: 336 h del plan completo de la fase 2 con refinería de diésel y convoy de requisa
        /// horario. Con la autorización del taller (refinería autorizada, repuestos gastados y
        /// cartuchos fabricados) las revisiones de grupos electrógenos y vehículos pasan a Base
        /// Central. La partida levanta el taller de fabricación (cola de rodamientos, filtros y
        /// repuestos con tope) y deja la programación al jefe de taller; el control opera igual sin
        /// taller. Cada minuto audita que ningún grupo parado en taller entrega potencia y que la
        /// programación no mete en revisión más de un grupo a la vez; al cierre comprueba las
        /// revisiones hechas, el material gastado contra las fichas, las averías del control, la
        /// producción frente a él, la continuidad de una gemela guardada con un grupo en taller y el
        /// coste del subsistema y del panel.
        /// </summary>
        private static void Workshop(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            game.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            GameManager control = Program.CreateGame(seed);
            control.Start();
            IndustryOperator ops = WorkshopOperator(true), twinOps = WorkshopOperator(true), controlOps = WorkshopOperator(false);
            int tps = game.Config.TicksPerSecond;
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            LineState lines = game.Context.Services.Get<LineState>();
            PowerGridState grid = game.Context.Services.Get<PowerGridState>();
            ServiceState service = game.Context.Services.Get<ServiceState>();
            ServiceState controlService = control.Context.Services.Get<ServiceState>();
            PowerGridState controlGrid = control.Context.Services.Get<PowerGridState>();
            FuelState fuel = game.Context.Services.Get<FuelState>();
            FuelState controlFuel = control.Context.Services.Get<FuelState>();
            ItemId bearing = eco.Catalog.Require(ItemKeys.Bearings);
            ItemId filter = eco.Catalog.Require(ItemKeys.Filters);

            double bearingsMade = 0, filtersMade = 0, partsMade = 0;
            game.Context.Events.Subscribe<ProductionCompleted>(e =>
            {
                if (e.Manual) return;
                if (e.ItemKey == ItemKeys.Bearings) bearingsMade += e.Amount;
                else if (e.ItemKey == ItemKeys.Filters) filtersMade += e.Amount;
                else if (e.ItemKey == ItemKeys.SpareParts && e.SourceId.StartsWith("rec.auto.parts", StringComparison.Ordinal)) partsMade += e.Amount;
            });

            int unlockMinute = -1, controlUnlockMinute = -1, workshopMinute = -1, twinSavedAt = -1, firstServiceMinute = -1;
            int outputFaults = 0, rotationFaults = 0, inServiceMinutes = 0, controlBrokenMinutes = 0, controlFirstBreakdown = -1;
            int controlDownKwMinutes = 0;
            double boxes = 0, controlBoxes = 0, lastDayRounds = 0, controlLastDayRounds = 0;
            var outBefore = new System.Collections.Generic.HashSet<string>();
            var controlOutBefore = new System.Collections.Generic.HashSet<string>();
            bool reloadMatches = false, unlockAnnounced = false;
            long ticksMeasured = 0, allocated = 0;
            double elapsedUs = 0;

            for (int minute = 1; minute <= WorkshopHours * 60; minute++)
            {
                ops.Decide(game);
                twinOps.Decide(twin);
                controlOps.Decide(control);
                if (minute % 60 == 0)
                {
                    boxes += Requisition(game);
                    Requisition(twin);
                    controlBoxes += Requisition(control);
                }

                if (minute > 300 * 60 && minute <= 301 * 60)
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
                if (minute == (WorkshopHours - 24) * 60)
                {
                    lastDayRounds = -game.Context.Counters.Get(ProductionCounters.Rounds);
                    controlLastDayRounds = -control.Context.Counters.Get(ProductionCounters.Rounds);
                }

                if (unlockMinute < 0 && ServiceState.IsActive(game.Context))
                {
                    unlockMinute = minute;
                    unlockAnnounced = game.Log.FindLatestContaining("EL TALLER DIVISIONAL SE TRASLADA AL FRENTE").IsValid;
                }

                if (controlUnlockMinute < 0 && ServiceState.IsActive(control.Context)) controlUnlockMinute = minute;
                if (workshopMinute < 0 && lines.CountOf("line.workshop") > 0) workshopMinute = minute;
                if (firstServiceMinute < 0 && service.ServicesDone > 0) firstServiceMinute = minute;

                // Grupos que ya estaban en taller o averiados al minuto anterior no entregan potencia
                // (el que entra en taller en este ciclo aún ha marchado en él); un grupo en revisión a la vez.
                int ordinary = 0;
                for (int i = 0; i < service.Records.Count; i++)
                {
                    ServiceRecord r = service.Records[i];
                    if (!r.IsGenerator) continue;
                    if (r.InService && !r.Repair) ordinary++;
                    if (r.InService) inServiceMinutes++;
                    if (r.Generator != null && r.Generator.OutOfService && outBefore.Contains(r.Key) && r.Generator.OutputKw > 1e-9) outputFaults++;
                }

                if (ordinary > 1) rotationFaults++;
                outBefore.Clear();
                foreach (ServiceRecord r in service.Records)
                {
                    if (r.Generator != null && r.Generator.OutOfService) outBefore.Add(r.Key);
                }

                for (int i = 0; i < controlService.Records.Count; i++)
                {
                    ServiceRecord r = controlService.Records[i];
                    if (!r.Broken) continue;
                    controlBrokenMinutes++;
                    if (controlFirstBreakdown < 0) controlFirstBreakdown = minute;
                    if (r.IsGenerator)
                    {
                        controlDownKwMinutes += (int)r.GeneratorDefinition.CapacityKw;
                        if (r.Generator != null && controlOutBefore.Contains(r.Key) && r.Generator.OutputKw > 1e-9) outputFaults++;
                    }
                }

                controlOutBefore.Clear();
                foreach (ServiceRecord r in controlService.Records)
                {
                    if (r.Generator != null && r.Generator.OutOfService) controlOutBefore.Add(r.Key);
                }

                // Gemela: guardado y carga con un grupo en taller.
                ServiceState twinService = twin.Context.Services.Get<ServiceState>();
                if (twinSavedAt < 0 && twinService.Records.Any(r => r.IsGenerator && r.InService))
                {
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    reloadMatches = load.Status == LoadStatus.Loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    ServiceRecord inShop = twinService.Records.First(r => r.IsGenerator && r.InService);
                    twin.Dispose();
                    twin = load.Game;
                    twinSavedAt = minute;
                    Line("GEMELA GUARDADA EN EL MIN " + minute + " CON " + inShop.Callsign + " EN TALLER (" + F(Math.Ceiling(inShop.Remaining)) + " MIN PENDIENTES)");
                }
            }

            int expectedBearings = 0, expectedFilters = 0;
            foreach (ServiceRecord r in service.Records)
            {
                int interventions = r.Services + (r.InService ? 1 : 0);
                expectedBearings += interventions * (int)Math.Round(r.Cost.AmountOf(bearing));
                expectedFilters += interventions * (int)Math.Round(r.Cost.AmountOf(filter));
            }

            double bearingsUsed = eco.Base.LifetimeOut(bearing), filtersUsed = eco.Base.LifetimeOut(filter);
            double rounds = game.Context.Counters.Get(ProductionCounters.Rounds);
            double controlRounds = control.Context.Counters.Get(ProductionCounters.Rounds);
            lastDayRounds += rounds;
            controlLastDayRounds += controlRounds;
            DutyRecord liaison = fuel.Of(DutyService.Ration), controlLiaison = controlFuel.Of(DutyService.Ration);
            DutyRecord casings = fuel.Of(DutyService.Casings), controlCasings = controlFuel.Of(DutyService.Casings);
            int controlGenBreakdowns = controlService.Records.Where(r => r.IsGenerator).Sum(r => r.Breakdowns);
            int controlVehBreakdowns = controlService.Records.Where(r => !r.IsGenerator).Sum(r => r.Breakdowns);
            int workshopMachines = lines.Lines.Where(l => l.Definition.Id == "line.workshop").Sum(l => l.Machines);

            Line("AUTORIZACIÓN DEL TALLER: MIN " + unlockMinute + " (CONTROL MIN " + controlUnlockMinute + ") · TALLER DE FABRICACIÓN EN SERVICIO EN EL MIN " + workshopMinute
                + " · " + workshopMachines + " MÁQUINAS · PRIMERA REVISIÓN EN EL MIN " + firstServiceMinute);
            Line("TALLER: " + F(bearingsMade) + " RODAMIENTOS · " + F(filtersMade) + " KITS DE FILTROS · " + F(partsMade) + " REPUESTOS · GASTADO EN REVISIONES "
                + F(bearingsUsed) + " ROD (FICHAS " + expectedBearings + ") Y " + F(filtersUsed) + " FLT (FICHAS " + expectedFilters + ")");
            Line("REVISIONES: " + service.ServicesDone + " HECHAS · " + service.Repairs + " REPARACIONES · " + service.Breakdowns + " AVERÍAS · "
                + F(game.Context.Counters.Get(ProductionCounters.ServiceOverdue)) + " VENCIDAS · " + inServiceMinutes + " GRUPO-MIN EN TALLER · " + rotationFaults
                + " MINUTOS CON DOS GRUPOS EN REVISIÓN · " + outputFaults + " ENTREGAS DE GRUPOS PARADOS");
            foreach (ServiceRecord r in service.Records)
            {
                Line("  " + r.Callsign + " · " + r.Name + " · " + ServiceState.Usage(r, r.Usage) + " / " + ServiceState.Usage(r, r.Interval) + " · TOTAL "
                    + ServiceState.Usage(r, r.TotalUsage) + " · " + r.Services + " REVISIONES · " + ServiceState.Label(r.Condition));
            }

            Line("CONTROL SIN TALLER: " + controlGenBreakdowns + " AVERÍAS DE GRUPO · " + controlVehBreakdowns + " AVERÍAS DE VEHÍCULO (PRIMERA EN EL MIN " + controlFirstBreakdown
                + ") · " + controlBrokenMinutes + " ACTIVO-MIN AVERIADOS · " + F(controlDownKwMinutes / 60.0) + " KWH DE GRUPOS PERDIDOS · "
                + F(control.Context.Counters.Get(ProductionCounters.ServiceOverdue)) + " VENCIDAS");
            Line("FLOTA: ENLACE " + liaison.Runs + " / " + liaison.Missed + " CANCELADAS · VAINAS " + casings.Runs + " / " + casings.Missed
                + " · CONTROL ENLACE " + controlLiaison.Runs + " / " + controlLiaison.Missed + " · VAINAS " + controlCasings.Runs + " / " + controlCasings.Missed);
            Line("GASÓLEO QUEMADO EN GRUPOS: " + F(game.Context.Counters.Get(ProductionCounters.FuelBurned)) + " L · CONTROL "
                + F(control.Context.Counters.Get(ProductionCounters.FuelBurned)) + " L · LÍNEAS SIN ENERGÍA AL CIERRE " + grid.UnpoweredLines + " (CONTROL " + controlGrid.UnpoweredLines + ")");
            Line("PRODUCCIÓN: " + F(rounds) + " CARTUCHOS · " + F(boxes) + " CAJAS REQUISADAS · CONTROL " + F(controlRounds) + " CARTUCHOS · " + F(controlBoxes) + " CAJAS ("
                + (rounds / Math.Max(1, controlRounds) * 100).ToString("0.0", CultureInfo.InvariantCulture) + " % / "
                + (boxes / Math.Max(1, controlBoxes) * 100).ToString("0.0", CultureInfo.InvariantCulture) + " %) · ÚLTIMA JORNADA " + F(lastDayRounds) + " CARTUCHOS (CONTROL "
                + F(controlLastDayRounds) + ", " + (lastDayRounds / Math.Max(1, controlLastDayRounds) * 100).ToString("0.0", CultureInfo.InvariantCulture) + " %)");

            var model = new WorkshopModel();
            model.Refresh(game);
            Line(model.StockText);
            Line(model.LinesText);
            Line(model.DemandText);
            Line(model.SummaryText);
            Line(model.AutoText);
            foreach (ServiceRow row in model.Rows) Line("  " + row.Callsign + " · " + row.UsageText + " · " + row.StateText + " · " + row.CostText);
            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(game);
            Line(dashboard.WorkshopText);
            ulong hashBefore = game.ComputeStateHash();
            const int Refreshes = 2000;
            long modelAlloc = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < Refreshes; i++) model.Refresh(game);
            watch.Stop();
            double refreshUs = watch.Elapsed.TotalMilliseconds * 1000.0 / Refreshes;
            double refreshBytes = (GC.GetAllocatedBytesForCurrentThread() - modelAlloc) / (double)Refreshes;
            bool neutral = game.ComputeStateHash() == hashBefore;
            double usPerTick = ticksMeasured > 0 ? elapsedUs / ticksMeasured : 0;
            double bytesPerTick = ticksMeasured > 0 ? (double)allocated / ticksMeasured : 0;
            Line(string.Format(CultureInfo.InvariantCulture, "COSTE: {0:0.0} µS/CICLO · {1:0.0} B/CICLO CON {2} LÍNEAS · PANEL {3:0.0} µS Y {4:0} B POR REFRESCO",
                usPerTick, bytesPerTick, lines.Lines.Count, refreshUs, refreshBytes));

            report.Check("TALLER: el Alto Mando traslada las revisiones a Base Central y la partida levanta el taller de fabricación",
                unlockMinute > 0 && controlUnlockMinute > 0 && unlockAnnounced && workshopMinute >= unlockMinute && workshopMachines > 0);
            report.Check("TALLER: el taller fabrica rodamientos, filtros y repuestos con su cola",
                bearingsMade > 0 && filtersMade > 0 && partsMade > 0);
            report.Check("TALLER: con taller, revisiones al día: ninguna avería ni servicio de flota cancelado",
                service.ServicesDone > 0 && service.Breakdowns == 0 && service.Repairs == 0 && liaison.Missed + casings.Missed == 0);
            report.Check("TALLER: el material gastado es exactamente el de las revisiones de las fichas",
                Math.Abs(bearingsUsed - expectedBearings) < 1e-6 && Math.Abs(filtersUsed - expectedFilters) < 1e-6 && expectedBearings > 0);
            report.Check("TALLER: ningún grupo parado o averiado entrega potencia; un solo grupo en revisión programada a la vez",
                outputFaults == 0 && rotationFaults == 0 && inServiceMinutes > 0);
            report.Check("TALLER: sin taller el control acumula averías de grupos y vehículos y pierde salidas de flota",
                controlGenBreakdowns > 0 && controlVehBreakdowns > 0 && controlLiaison.Missed + controlCasings.Missed > 0);
            // El taller cuesta obra, potencia y material desde la autorización; las averías del control llegan al final del
            // horizonte (grupos a 150 h de marcha): a la par en la campaña y por encima en la última jornada.
            report.Check("TALLER: con taller, producción a la par del control (≥ 97 %) y superior en la última jornada, con el control averiado",
                rounds >= 0.97 * controlRounds && boxes >= 0.97 * controlBoxes && lastDayRounds > controlLastDayRounds && controlDownKwMinutes > 0);
            report.Check("TALLER: panel y tablero muestran existencias, fichas y programación",
                model.Visible && model.Active && model.Rows.Count == service.Records.Count && model.Rows.Count >= 3 && dashboard.WorkshopText.StartsWith("TALLER: ", StringComparison.Ordinal));
            report.Check("TALLER: gemela guardada con un grupo en taller idéntica a la partida al cierre",
                twinSavedAt > 0 && reloadMatches && twin.ComputeStateHash() == game.ComputeStateHash());
            report.Check("TALLER: coste estable (< 50 µs y < 64 B por ciclo; panel < 50 µs y < 2 KB por refresco, sin alterar el estado)",
                usPerTick < 50 && bytesPerTick < 64 && refreshUs < 50 && refreshBytes < 2048 && neutral);
            game.Dispose();
            twin.Dispose();
            control.Dispose();
        }

        private static IndustryOperator WorkshopOperator(bool workshop)
        {
            return new IndustryOperator(IndustryOperator.PlanUpTo(workshop ? 23 : 22))
            {
                MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true, Recycle = true, Palletize = true, Reform = true,
                FuelReserve = 60,
            };
        }
    }
}
