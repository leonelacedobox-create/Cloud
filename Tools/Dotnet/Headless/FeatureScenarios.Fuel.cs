using System;
using System.Collections.Generic;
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
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int FuelHours = 336;

        /// <summary>
        /// 0.0.22: 336 h del plan completo de la fase 2 con convoy de requisa horario. Al autorizarse
        /// el racionamiento (gasóleo quemado y cartuchos fabricados) el Alto Mando reduce a la mitad
        /// el cupo de los grupos y la flota pasa a gastar del depósito propio; el trasvase manual
        /// agota el perímetro. La partida levanta la refinería de diésel cuando el gasóleo escasea
        /// y no quedan reformas pendientes (bombeo y destilación con tope), fija una reserva de flota
        /// de 60 L y deja el régimen al jefe de combustibles; el control opera igual sin refinería.
        /// Cada minuto audita que los grupos no queman bajo la reserva, que solo quedan sin grupos
        /// las prioridades que el régimen excluye y que ninguna línea racionada carga la red; al
        /// cierre comprueba el balance de masa del crudo, los servicios del parque móvil, la
        /// comparación con el control, la continuidad de una gemela guardada con la refinería en
        /// servicio y el coste del subsistema y del panel.
        /// </summary>
        private static void Fuel(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            game.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            GameManager control = Program.CreateGame(seed);
            control.Start();
            IndustryOperator ops = FuelOperator(true), twinOps = FuelOperator(true), controlOps = FuelOperator(false);
            int tps = game.Config.TicksPerSecond;
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            LineState lines = game.Context.Services.Get<LineState>();
            PowerGridState grid = game.Context.Services.Get<PowerGridState>();
            FuelState fuel = game.Context.Services.Get<FuelState>();
            FuelState controlFuel = control.Context.Services.Get<FuelState>();
            PowerGridState controlGrid = control.Context.Services.Get<PowerGridState>();
            ItemId fuelItem = eco.Catalog.Require(ItemKeys.Fuel);
            ItemId crudeItem = eco.Catalog.Require(ItemKeys.Crude);

            double pumped = 0, distilled = 0, crudeByCycles = 0, manualFuel = 0, controlManualFuel = 0;
            game.Context.Events.Subscribe<ProductionCompleted>(e =>
            {
                if (e.Manual)
                {
                    if (e.ItemKey == ItemKeys.Fuel) manualFuel += e.Amount;
                    return;
                }

                if (e.ItemKey == ItemKeys.Crude) pumped += e.Amount;
                if (e.ItemKey != ItemKeys.Fuel || !e.SourceId.StartsWith("rec.auto.diesel", StringComparison.Ordinal)) return;
                distilled += e.Amount;
                // Crudo cargado por los ciclos entregados: salida / (salida nominal × rendimiento) × entrada.
                RecipeDefinition r = lines.Recipes.Require(e.SourceId);
                ProductionLine still = LineWith(lines, r);
                crudeByCycles += e.Amount / (r.Outputs[0].Amount * still.YieldFactor) * r.Inputs.AmountOf(crudeItem);
            });
            control.Context.Events.Subscribe<ProductionCompleted>(e =>
            {
                if (e.Manual && e.ItemKey == ItemKeys.Fuel) controlManualFuel += e.Amount;
            });

            int unlockMinute = -1, controlUnlockMinute = -1, refineryMinute = -1, twinSavedAt = -1, twinRefineryAt = -1;
            int floorFaults = 0, rationFaults = 0, loadFaults = 0, highRationed = 0;
            int rationedLineMinutes = 0, controlRationedLineMinutes = 0, minAutonomyMinute = -1;
            var regimeMinutes = new int[3];
            var controlRegimeMinutes = new int[3];
            double minAutonomy = double.PositiveInfinity, controlMinAutonomy = double.PositiveInfinity;
            int fuelOutMinutes = 0, controlFuelOutMinutes = 0;
            double boxes = 0, controlBoxes = 0;
            bool reloadMatches = false, unlockAnnounced = false;
            long ticksMeasured = 0, allocated = 0;
            double elapsedUs = 0;
            double crudeIn = 0, crudeOut = 0;

            for (int minute = 1; minute <= FuelHours * 60; minute++)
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

                double genBefore = GeneratorFuel(grid);
                double fleetBefore = fuel.FleetFuel;
                double crudeBefore = eco.Base.Get(crudeItem);
                double pumpedBefore = pumped;
                // Coste medido en 6 h (0.0.87, como los bancos de industria desde 0.0.86): en una sola hora un despacho con sus partes
                // de radio movía la cifra varios bytes por ciclo.
                if (minute > 300 * 60 && minute <= 306 * 60)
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
                crudeIn += pumped - pumpedBefore;
                crudeOut += Math.Max(0, crudeBefore + (pumped - pumpedBefore) - eco.Base.Get(crudeItem));

                if (unlockMinute < 0 && FuelState.IsActive(game.Context))
                {
                    unlockMinute = minute;
                    unlockAnnounced = game.Log.FindLatestContaining("AUTORIZADA LA REFINERÍA DE DIÉSEL Y EL RACIONAMIENTO DE COMBUSTIBLE").IsValid;
                }

                if (controlUnlockMinute < 0 && FuelState.IsActive(control.Context)) controlUnlockMinute = minute;
                if (refineryMinute < 0 && lines.CountOf("line.diesel") >= 2) refineryMinute = minute;
                if (grid.FuelOut) fuelOutMinutes++;
                if (controlGrid.FuelOut) controlFuelOutMinutes++;
                if (unlockMinute > 0)
                {
                    regimeMinutes[(int)fuel.Effective]++;
                    if (fuel.AutonomyHours < minAutonomy)
                    {
                        minAutonomy = fuel.AutonomyHours;
                        minAutonomyMinute = minute;
                    }

                    // Los grupos no queman bajo la reserva (las salidas de flota sí pueden tirar de ella).
                    double stock = eco.Base.Get(fuelItem);
                    if (stock + 1e-6 < fuel.FleetReserve && GeneratorFuel(grid) > genBefore + 1e-9 && Math.Abs(fuel.FleetFuel - fleetBefore) < 1e-9) floorFaults++;
                    rationedLineMinutes += Rationed(lines, grid.RationRegime, ref rationFaults, ref loadFaults, ref highRationed);
                }

                if (controlUnlockMinute > 0)
                {
                    controlRegimeMinutes[(int)controlFuel.Effective]++;
                    controlMinAutonomy = Math.Min(controlMinAutonomy, controlFuel.AutonomyHours);
                    int ignored = 0, ignored2 = 0, ignored3 = 0;
                    controlRationedLineMinutes += Rationed(control.Context.Services.Get<LineState>(), controlGrid.RationRegime, ref ignored, ref ignored2, ref ignored3);
                }

                // Gemela: guardado y carga en pleno racionamiento con la refinería en marcha.
                FuelState twinFuel = twin.Context.Services.Get<FuelState>();
                bool twinRefinery = twin.Context.Services.Get<LineState>().CountOf("line.diesel") >= 2;
                if (twinRefinery && twinRefineryAt < 0) twinRefineryAt = minute;
                if (twinSavedAt < 0 && twinRefinery && (twinFuel.Effective != FuelRegime.Free || minute >= twinRefineryAt + 600))
                {
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    reloadMatches = load.Status == LoadStatus.Loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    twin.Dispose();
                    twin = load.Game;
                    twinSavedAt = minute;
                    Line("GEMELA GUARDADA EN EL MIN " + minute + " EN RÉGIMEN " + FuelState.Label(twinFuel.Effective) + " CON "
                        + F(twin.Context.Services.Get<EconomyState>().Base.Get(fuelItem)) + " L DE GASÓLEO");
                }
            }

            // Servicios del parque móvil.
            DutyRecord liaison = fuel.Of(DutyService.Ration), casings = fuel.Of(DutyService.Casings);
            DutyRecord controlLiaison = controlFuel.Of(DutyService.Ration), controlCasings = controlFuel.Of(DutyService.Casings);
            double dutyLiters = fuel.Duties.Sum(d => d.Liters);
            double fleetCounter = game.Context.Counters.Get(ProductionCounters.FleetFuel);
            int hoursActive = unlockMinute > 0 ? (FuelHours * 60 - unlockMinute) / 60 : 0;
            double crudeStock = eco.Base.Get(crudeItem);
            double rounds = game.Context.Counters.Get(ProductionCounters.Rounds);
            double controlRounds = control.Context.Counters.Get(ProductionCounters.Rounds);
            double burned = game.Context.Counters.Get(ProductionCounters.FuelBurned);
            double controlBurned = control.Context.Counters.Get(ProductionCounters.FuelBurned);
            int dieselMachines = lines.Lines.Where(l => l.Definition.Id == "line.diesel").Sum(l => l.Machines);

            Line("AUTORIZACIÓN DE RACIONAMIENTO: MIN " + unlockMinute + " (CONTROL MIN " + controlUnlockMinute + ") · REFINERÍA EN SERVICIO EN EL MIN " + refineryMinute
                + " · " + dieselMachines + " MÁQUINAS (" + ops.RefineryExpansions + " AMPLIACIONES) · RESERVA " + F(fuel.FleetReserve) + " L (" + ops.FuelOrders + " ÓRDENES)");
            Line("REFINERÍA: " + F(crudeIn) + " L DE CRUDO BOMBEADOS · " + F(crudeOut) + " L CARGADOS EN LA COLUMNA (" + F(crudeByCycles) + " L EN CICLOS ENTREGADOS) · "
                + F(crudeStock) + " L EN EXISTENCIA · " + F(distilled) + " L DE GASÓLEO");
            Line("GASÓLEO QUEMADO EN GRUPOS: " + F(burned) + " L (CONTROL " + F(controlBurned) + " L) · TRASVASE MANUAL " + F(manualFuel) + " L (CONTROL " + F(controlManualFuel) + " L)"
                + " · EXISTENCIA AL CIERRE " + F(eco.Base.Get(fuelItem)) + " L (CONTROL " + F(control.Context.Services.Get<EconomyState>().Base.Get(fuelItem)) + " L)");
            Line("RÉGIMEN (MIN LIBRE/RACIONADO/MÍNIMO): " + string.Join("/", regimeMinutes) + " · CONTROL " + string.Join("/", controlRegimeMinutes) + " · CAMBIOS "
                + fuel.RegimeChanges + " (CONTROL " + controlFuel.RegimeChanges + ") · AUTONOMÍA MÍNIMA " + FuelSystem.Hours(minAutonomy) + " EN EL MIN " + minAutonomyMinute
                + " (CONTROL " + FuelSystem.Hours(controlMinAutonomy) + ")");
            Line("LÍNEAS SIN GRUPOS: " + rationedLineMinutes + " LÍNEA-MIN (CONTROL " + controlRationedLineMinutes + ") · " + rationFaults + " FUERA DE RÉGIMEN · " + loadFaults
                + " CON CARGA · " + highRationed + " DE BARRA PRIORITARIA · GRUPOS SIN GASÓLEO " + fuelOutMinutes + " MIN (CONTROL " + controlFuelOutMinutes + ") · "
                + floorFaults + " QUEMAS BAJO LA RESERVA");
            Line("FLOTA: ENLACE " + liaison.Runs + " SALIDAS / " + liaison.Missed + " CANCELADAS · VAINAS " + casings.Runs + " / " + casings.Missed + " · " + F(fuel.FleetFuel)
                + " L · CONTROL ENLACE " + controlLiaison.Runs + " / " + controlLiaison.Missed + " · VAINAS " + controlCasings.Runs + " / " + controlCasings.Missed + " · "
                + F(controlFuel.FleetFuel) + " L");
            Line("PERÍMETRO: " + F(fuel.Siphoned) + " L TRASVASADOS, RENDIMIENTO " + F(fuel.PerimeterYield * 100) + " % · CONTROL " + F(controlFuel.Siphoned) + " L, "
                + F(controlFuel.PerimeterYield * 100) + " %");
            Line("PRODUCCIÓN: " + F(rounds) + " CARTUCHOS · " + F(boxes) + " CAJAS REQUISADAS · CONTROL " + F(controlRounds) + " CARTUCHOS · " + F(controlBoxes) + " CAJAS ("
                + (rounds / Math.Max(1, controlRounds) * 100).ToString("0.0", CultureInfo.InvariantCulture) + " % / "
                + (boxes / Math.Max(1, controlBoxes) * 100).ToString("0.0", CultureInfo.InvariantCulture) + " %)");

            // Panel de combustible y tablero.
            var model = new FuelModel();
            model.Refresh(game);
            Line(model.StockText);
            Line(model.BalanceText);
            Line(model.AutonomyText);
            Line(model.RegimeText);
            Line(model.ReserveText);
            Line(model.RefineryText);
            foreach (DutyRow row in model.Duties) Line("  " + row.Name + " · " + row.VehicleText + " · " + row.NextText + " · " + row.StatsText);
            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(game);
            Line(dashboard.FuelText);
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

            report.Check("COMBUSTIBLE: el Alto Mando autoriza el racionamiento por gasóleo quemado y cartuchos; la refinería entra en servicio",
                unlockMinute > 0 && controlUnlockMinute > 0 && refineryMinute >= unlockMinute && unlockAnnounced);
            report.Check("COMBUSTIBLE: la refinería bombea crudo y lo destila a gasóleo con balance de masa cerrado",
                crudeIn > 0 && distilled > 0 && crudeOut - crudeByCycles > -1e-6 && crudeOut - crudeByCycles <= 8 * dieselMachines + 1e-6);
            report.Check("COMBUSTIBLE: los grupos nunca queman por debajo de la reserva de flota", floorFaults == 0 && fuel.FleetReserve > 0);
            report.Check("COMBUSTIBLE: el racionamiento solo deja sin grupos las prioridades excluidas y sin carga en la red",
                rationFaults == 0 && loadFaults == 0 && highRationed == 0);
            report.Check("COMBUSTIBLE: el parque móvil gasta lo que registra y el enlace sale cada 8 h",
                Math.Abs(dutyLiters - fuel.FleetFuel) < 1e-6 && Math.Abs(fleetCounter - fuel.FleetFuel) < 1e-6 && liaison.Runs + liaison.Missed >= hoursActive / 8 - 1 && liaison.Runs > 0);
            report.Check("COMBUSTIBLE: sin refinería el control agota el perímetro y raciona; con ella, ningún servicio cancelado y menos de la cuarta parte del racionamiento",
                liaison.Missed + casings.Missed == 0 && controlFuel.PerimeterYield <= FuelState.PerimeterFloor + 0.05 && fuel.PerimeterYield >= 0.95
                && rationedLineMinutes * 4 <= controlRationedLineMinutes && regimeMinutes[0] >= controlRegimeMinutes[0]);
            // 0.0.51: con la chatarra de ZI sostenido el control, sin refinería ni grupos que alimentar, convierte más
            // chatarra en cartuchos; la refinería se mide al 95 % en cartuchos y al 97 % en cajas.
            report.Check("COMBUSTIBLE: con refinería, producción a la par del control (≥ 95 % de cartuchos y ≥ 97 % de cajas requisadas)",
                rounds >= 0.95 * controlRounds && boxes >= 0.97 * controlBoxes);
            report.Check("COMBUSTIBLE: panel y tablero muestran parque, régimen, reserva y servicios",
                model.Visible && model.Active && model.Duties.Count == 2 && dashboard.FuelText.StartsWith("COMBUSTIBLE: ", StringComparison.Ordinal));
            report.Check("COMBUSTIBLE: gemela guardada con la refinería en servicio idéntica a la partida al cierre",
                twinSavedAt > 0 && reloadMatches && twin.ComputeStateHash() == game.ComputeStateHash());
            report.Check("COMBUSTIBLE: coste estable (< 50 µs y < 64 B por ciclo; panel < 50 µs y < 2 KB por refresco, sin alterar el estado)",
                usPerTick < 50 && bytesPerTick < 64 && refreshUs < 50 && refreshBytes < 2048 && neutral);
            game.Dispose();
            twin.Dispose();
            control.Dispose();
        }

        private static IndustryOperator FuelOperator(bool refinery)
        {
            // Desde 0.0.23 la partida con refinería levanta también el taller: sin revisiones propias la flota se avería.
            return new IndustryOperator(IndustryOperator.PlanUpTo(refinery ? 23 : 21))
            {
                MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true, Recycle = true, Palletize = true, Reform = true,
                FuelReserve = refinery ? 60 : double.NaN,
            };
        }

        private static double GeneratorFuel(PowerGridState grid)
        {
            double total = 0;
            for (int i = 0; i < grid.Generators.Count; i++) total += grid.Generators[i].FuelUsed;
            return total;
        }

        /// <summary>
        /// Primera línea con la receta (falla como <c>First</c> si no hay ninguna). Sin cierre:
        /// el suscriptor corre dentro del ciclo medido, y un cierre sobre la receta se creaba en
        /// cada entrega de cualquier línea, por la forma en que C# eleva las variables capturadas
        /// (0.0.94).
        /// </summary>
        private static ProductionLine LineWith(LineState lines, RecipeDefinition recipe)
        {
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                if (lines.Lines[i].Recipe == recipe) return lines.Lines[i];
            }

            throw new InvalidOperationException("Ninguna línea con la receta " + recipe.Id + ".");
        }

        /// <summary>Líneas sin grupos por racionamiento este minuto; cuenta las que no corresponden al régimen o cargan la red.</summary>
        private static int Rationed(LineState lines, FuelRegime regime, ref int faults, ref int loaded, ref int high)
        {
            int n = 0;
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                ProductionLine l = lines.Lines[i];
                if (l.Cut != PowerCut.Rationed || l.Powered) continue;
                n++;
                if (l.Priority == PowerPriority.High) high++;
                bool allowed = regime == FuelRegime.Minimum ? l.Priority != PowerPriority.High : regime == FuelRegime.Rationed && l.Priority == PowerPriority.Low;
                if (!allowed) faults++;
                if (l.IsProducing) loaded++;
            }

            return n;
        }
    }
}
