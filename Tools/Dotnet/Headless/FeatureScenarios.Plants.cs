using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Events;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Plants;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int PlantHours = 144;

        /// <summary>
        /// 0.0.21: 144 h del plan completo de la fase 2 (colas, reciclaje, muelle; desde 0.0.22 con
        /// refinería de diésel a demanda de gasóleo) con convoy de
        /// requisa horario. La partida con jefe de plantas ordena cada reforma en cuanto la planta
        /// alcanza su hito y puede pagarla, de una en una, y monta el utillaje que autorizan; el
        /// control opera igual sin reformar. Cada minuto audita que las líneas de una planta en
        /// reforma están paradas y sin carga eléctrica; al cierre comprueba anuncios únicos por hito,
        /// reformas en orden, modificadores vigentes iguales a la suma de las reformas concluidas,
        /// producción con utillaje autorizado, continuidad de una gemela guardada a mitad de reforma,
        /// y el coste del subsistema y del panel.
        /// </summary>
        private static void Plants(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            game.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            GameManager control = Program.CreateGame(seed);
            control.Start();
            IndustryOperator ops = PlantOperator(true), twinOps = PlantOperator(true), controlOps = PlantOperator(false);
            int tps = game.Config.TicksPerSecond;
            PlantState plants = game.Context.Services.Get<PlantState>();
            LineState lines = game.Context.Services.Get<LineState>();
            double boxes = 0, controlBoxes = 0, gatedOutput = 0;
            var gatedByRecipe = new SortedDictionary<string, double>(StringComparer.Ordinal);
            game.Context.Events.Subscribe<ProductionCompleted>(e =>
            {
                RecipeDefinition r;
                if (!lines.Recipes.TryGet(e.SourceId, out r) || r.RequiredPlant == null) return;
                gatedOutput += e.Amount;
                double v;
                gatedByRecipe.TryGetValue(r.ShortLabel ?? r.Name, out v);
                gatedByRecipe[r.ShortLabel ?? r.Name] = v + e.Amount;
            });

            int refitMinutes = 0, refitFaults = 0, refitLines = 0, twinSavedAt = -1;
            bool reloadMatches = false;
            var reformLog = new List<string>();
            var reformMinutes = new Dictionary<string, int>(StringComparer.Ordinal);
            long ticksMeasured = 0, allocated = 0;
            double elapsedUs = 0;

            for (int minute = 1; minute <= PlantHours * 60; minute++)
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

                if (minute > 130 * 60 && minute <= 131 * 60)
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

                // Auditoría de parada: toda línea de una planta en reforma, detenida y sin carga.
                for (int p = 0; p < plants.Plants.Count; p++)
                {
                    PlantRecord record = plants.Plants[p];
                    if (!record.InReform) continue;
                    refitMinutes++;
                    int m;
                    reformMinutes.TryGetValue(record.Definition.Id, out m);
                    reformMinutes[record.Definition.Id] = m + 1;
                    for (int i = 0; i < lines.Lines.Count; i++)
                    {
                        ProductionLine l = lines.Lines[i];
                        if (l.Definition != record.Line) continue;
                        // El taller sigue trabajando (mantenimiento, reparación, investigación): nadie produce ni carga la red.
                        if (l.IsProducing || l.LoadKw > 0 || !l.Refitting) refitFaults++;
                        if (l.Status == LineStatus.Refit) refitLines++;
                    }
                }

                // Gemela: guardado y carga con una reforma a mitad de obra.
                if (twinSavedAt < 0)
                {
                    PlantRecord reforming = twin.Context.Services.Get<PlantState>().Plants.FirstOrDefault(r => r.InReform && r.ReformProgress >= 0.4);
                    if (reforming != null)
                    {
                        var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                        saves.Save(twin, SaveReason.Manual);
                        LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                        reloadMatches = load.Status == LoadStatus.Loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                        twin.Dispose();
                        twin = load.Game;
                        twinSavedAt = minute;
                        Line("GEMELA GUARDADA EN EL MIN " + minute + " CON " + reforming.Definition.Name + " EN REFORMA " + reforming.Reforming.Name + " ("
                            + (reforming.ReformProgress * 100).ToString("0", CultureInfo.InvariantCulture) + " %)");
                    }
                }
            }

            PlantState controlPlants = control.Context.Services.Get<PlantState>();
            int milestonesReached = 0, reformsDone = 0, orderFaults = 0, effectFaults = 0;
            var levels = new StringBuilder("NIVELES (REFORMAS/CONTROL):");
            foreach (PlantRecord record in plants.Plants)
            {
                PlantRecord c;
                controlPlants.TryGet(record.Definition.Id, out c);
                levels.Append(' ').Append(record.Line.Abbreviation).Append(' ').Append(record.Level).Append('/').Append(c.Level);
                foreach (PlantMilestone m in record.Definition.Milestones)
                {
                    if (m.Level <= record.Level) milestonesReached++;
                }

                // Reformas en orden: las concluidas son exactamente los hitos hasta el nivel reformado.
                int expectedReforms = record.Definition.Milestones.Count(m => m.Level <= record.ReformedLevel);
                if (record.Reforms != expectedReforms || record.ReformedLevel > record.Level) orderFaults++;
                reformsDone += record.Reforms;

                // Modificadores vigentes = efectos de las reformas concluidas, ni más ni menos.
                var expected = new List<StatModifier>();
                foreach (PlantMilestone m in record.Definition.Milestones)
                {
                    if (m.Level <= record.ReformedLevel) expected.AddRange(m.Effects);
                }

                IReadOnlyList<StatModifier> applied = game.Context.Modifiers.GetSource(PlantState.SourcePrefix + record.Line.Id);
                if ((applied?.Count ?? 0) != expected.Count) effectFaults++;
                else if (applied != null && applied.Where((x, i) => x.Stat != expected[i].Stat || x.Kind != expected[i].Kind || !x.Value.Equals(expected[i].Value)).Any()) effectFaults++;
                if (record.ReformedLevel > 0)
                {
                    reformLog.Add(record.Definition.Name + " NV " + record.Level + " (" + record.Hours.ToString("0", CultureInfo.InvariantCulture) + " H-MÁQ.) · "
                        + record.Reforms + " REFORMAS · " + MinutesOf(reformMinutes, record.Definition.Id) + " MIN EN OBRA");
                }
            }

            double milestonesAnnounced = game.Context.Counters.Get(ProductionCounters.PlantMilestones);
            double reformsCounted = game.Context.Counters.Get(ProductionCounters.PlantReforms);
            double controlAnnounced = control.Context.Counters.Get(ProductionCounters.PlantMilestones);
            int controlReached = controlPlants.Plants.Sum(r => r.Definition.Milestones.Count(m => m.Level <= r.Level));
            double rounds = game.Context.Counters.Get(ProductionCounters.Rounds);
            double controlRounds = control.Context.Counters.Get(ProductionCounters.Rounds);
            double cycles = game.Context.Counters.Get(ProductionCounters.AutoCycles);
            double controlCycles = control.Context.Counters.Get(ProductionCounters.AutoCycles);

            // Planta de prensado: cadencia efectiva de sus líneas frente al control.
            PlantRecord press;
            plants.TryGet("plant.press", out press);
            double pressSpeed = game.Context.Modifiers.Factor("ind.press.speed");
            double controlPressSpeed = control.Context.Modifiers.Factor("ind.press.speed");
            int maxMachines = lines.Lines.Where(l => l.Definition.Id == "line.press").Select(l => l.MaxMachines).DefaultIfEmpty(0).Max();

            foreach (string s in reformLog) Line(s);
            Line(levels.ToString());
            Line("HITOS: " + F(milestonesAnnounced) + " ANUNCIADOS (" + milestonesReached + " ALCANZADOS) · " + F(reformsCounted) + " REFORMAS CONCLUIDAS · "
                + ops.ReformOrders + " ÓRDENES · " + refitMinutes + " MIN DE PLANTA EN OBRA · " + refitLines + " MUESTRAS DE LÍNEA EN REFORMA · " + refitFaults + " EN MARCHA O CON CARGA");
            Line("UTILLAJE AUTORIZADO: " + ops.ToolingSwaps + " COLAS O LÍNEAS REEQUIPADAS · " + F(gatedOutput) + " UNIDADES PRODUCIDAS ("
                + string.Join(", ", gatedByRecipe.Select(kv => kv.Key + " " + F(kv.Value))) + ")");
            Line("PRENSADO: CADENCIA ×" + pressSpeed.ToString("0.00", CultureInfo.InvariantCulture) + " (CONTROL ×" + controlPressSpeed.ToString("0.00", CultureInfo.InvariantCulture)
                + ") · PLAZAS POR LÍNEA " + maxMachines);
            Line("CHATARRA RECOGIDA: " + F(game.Context.Counters.Get(ProductionCounters.ScrapCollected)) + " KG · CONTROL " + F(control.Context.Counters.Get(ProductionCounters.ScrapCollected)) + " KG");
            Line("PRODUCCIÓN: " + F(rounds) + " CARTUCHOS · " + F(cycles) + " CICLOS · " + F(boxes) + " CAJAS REQUISADAS · CONTROL " + F(controlRounds) + " CARTUCHOS · "
                + F(controlCycles) + " CICLOS · " + F(controlBoxes) + " CAJAS · CONTROL " + F(controlAnnounced) + " HITOS ANUNCIADOS");

            // Panel de plantas y tablero.
            var model = new PlantsModel();
            model.Refresh(game);
            Line(model.SummaryText);
            foreach (PlantCard card in model.Cards)
            {
                Line("  " + card.Code + " " + card.LevelText + " · " + card.ProgressText + " · " + card.AppliedText + " · " + card.ReformTitle + ": " + card.ReformStatus);
            }

            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(game);
            Line(dashboard.PlantsText);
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

            report.Check("PLANTAS: cada hito alcanzado se anuncia una sola vez (reformas y control)",
                milestonesReached > 0 && milestonesAnnounced == milestonesReached && controlAnnounced == controlReached);
            report.Check("PLANTAS: el jefe de plantas ordena y concluye reformas en orden de hito; el control no reforma",
                ops.ReformOrders >= 3 && reformsCounted == reformsDone && orderFaults == 0 && reformsDone >= ops.ReformOrders - 1
                && control.Context.Counters.Get(ProductionCounters.PlantReforms) == 0 && controlOps.ReformOrders == 0);
            report.Check("PLANTAS: durante la obra ninguna línea de la planta produce ni carga la red", refitMinutes > 0 && refitLines > 0 && refitFaults == 0);
            report.Check("PLANTAS: los modificadores vigentes son exactamente los de las reformas concluidas", effectFaults == 0);
            report.Check("PLANTAS: la prensa reformada trabaja con +15 % de cadencia sobre el control",
                press != null && press.ReformedLevel >= 10 && Math.Abs(pressSpeed / controlPressSpeed - 1.15) < 1e-9);
            report.Check("PLANTAS: el utillaje autorizado por reforma entra en producción", ops.ToolingSwaps > 0 && gatedOutput > 0);
            // 0.0.51: con la chatarra de ZI sostenido la columna de control deja de estar tan limitada por material y las
            // horas de planta en obra pesan: la reforma se mide a la par (≥ 98 %), no por encima.
            report.Check("PLANTAS: con reformas, la producción del control a pesar de las horas en obra (≥ 98 % en cartuchos y cajas requisadas)",
                rounds >= 0.98 * controlRounds && boxes >= 0.98 * controlBoxes);
            report.Check("PLANTAS: panel y tablero muestran niveles y reformas", model.Visible && model.Cards.Count == plants.Plants.Count(r => r.Hours > 0 || lines.Lines.Any(l => l.Definition == r.Line)
                    || game.Context.Services.Get<Progression.Unlocks.UnlockState>().IsUnlocked(r.Line.RequiredUnlock))
                && dashboard.PlantsText.StartsWith("PLANTAS ", StringComparison.Ordinal));
            report.Check("PLANTAS: gemela guardada a mitad de reforma idéntica a la partida al cierre",
                twinSavedAt > 0 && reloadMatches && twin.ComputeStateHash() == game.ComputeStateHash());
            report.Check("PLANTAS: coste estable (< 50 µs y < 64 B por ciclo; panel < 50 µs y < 2 KB por refresco, sin alterar el estado)",
                usPerTick < 50 && bytesPerTick < 64 && refreshUs < 50 && refreshBytes < 2048 && neutral);
            game.Dispose();
            twin.Dispose();
            control.Dispose();
        }

        private static IndustryOperator PlantOperator(bool reform)
        {
            // Desde 0.0.22 el plan completo incluye la refinería de diésel a demanda de gasóleo.
            return new IndustryOperator(IndustryOperator.PlanUpTo(22))
            {
                MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true, Recycle = true, Palletize = true, Reform = reform,
                FuelReserve = 60,
            };
        }

        private static int MinutesOf(Dictionary<string, int> minutes, string id)
        {
            int m;
            return minutes.TryGetValue(id, out m) ? m : 0;
        }
    }
}
