using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System;
using Retaguardia.Core.Events;
using Retaguardia.Core.Logging;
using Retaguardia.Core;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Data;
using Retaguardia.Economy.Storage;
using Retaguardia.Economy;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>Resultado de una partida del escenario de paletizado.</summary>
        private sealed class DockRun
        {
            public GameManager Game;
            public IndustryOperator Ops;
            public double Boxes;
            public double MagazineFillSum;
            public double PeakMagazine;
            public double PeakDock;
            public int Samples;
            public int CappedMinutes;
            public int UnlockMinute = -1;
            public readonly List<double> Convoys = new List<double>();
        }

        /// <summary>
        /// 0.0.19: 120 h del plan de la fase 2 con colas y un convoy del Alto Mando cada 24 h (en
        /// lugar de la requisa horaria). La partida con muelle paletiza las cajas cerradas fuera
        /// del polvorín; el control suspende el paletizado en cuanto llega la autorización y las
        /// cajas esperan al convoy en el polvorín. Mide cajas expedidas por convoy, cartuchos,
        /// llenado del polvorín, minutos de empaquetado topado por llenado, accidentes, palés,
        /// muelle, manifiesto, continuidad tras guardar a las 90 h y coste.
        /// </summary>
        private static void Palletizing(Report report, ulong seed)
        {
            DockRun main = DockArm(seed, true);
            DockRun twin = DockArm(seed, true);
            DockRun control = DockArm(seed, false);
            int tps = main.Game.Config.TicksPerSecond;
            bool reloadMatches = false;
            long ticksMeasured = 0, allocated = 0;
            double elapsedUs = 0;
            var pallets = new Dictionary<string, double>(StringComparer.Ordinal);
            main.Game.Context.Events.Subscribe<ProductionCompleted>(e =>
            {
                if (!e.SourceId.StartsWith("rec.dock.palletize.", StringComparison.Ordinal)) return;
                double n;
                pallets.TryGetValue(e.ItemKey, out n);
                pallets[e.ItemKey] = n + e.Amount;
            });

            for (int minute = 1; minute <= 120 * 60; minute++)
            {
                // Seis horas medidas (0.0.91): una ráfaga de partes del frente no decide el coste por ciclo.
                if (minute > 106 * 60 && minute <= 112 * 60)
                {
                    StepArm(main, minute, () =>
                    {
                        long before = GC.GetAllocatedBytesForCurrentThread();
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        main.Game.Step(tps);
                        sw.Stop();
                        elapsedUs += sw.Elapsed.TotalMilliseconds * 1000.0;
                        allocated += GC.GetAllocatedBytesForCurrentThread() - before;
                        ticksMeasured += tps;
                    });
                }
                else
                {
                    StepArm(main, minute, null);
                }

                StepArm(twin, minute, null);
                StepArm(control, minute, null);
                if (minute == 90 * 60)
                {
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin.Game, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Game.Config);
                    reloadMatches = load.Status == LoadStatus.Loaded && load.Game.ComputeStateHash() == twin.Game.ComputeStateHash();
                    twin.Game.Dispose();
                    twin.Game = load.Game;
                }
            }

            GameManager game = main.Game;
            DockState dock = game.Context.Services.Get<DockState>();
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            double built = game.Context.Counters.Get(LogisticsCounters.Pallets);
            double palletBoxes = game.Context.Counters.Get(LogisticsCounters.PalletizedBoxes);
            double frames = game.Context.Counters.Get(LogisticsCounters.Frames);
            double held = game.Context.Counters.Get(LogisticsCounters.HeldSeconds);
            var model = new DockModel();
            model.Refresh(game);
            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(game);
            var mix = new System.Text.StringBuilder("PALÉS MONTADOS POR CALIBRE:");
            foreach (KeyValuePair<string, double> kv in pallets) mix.Append(' ').Append(eco.Catalog[eco.Catalog.Require(kv.Key)].Abbreviation).Append(' ').Append(F(kv.Value));

            Line("MUELLE AUTORIZADO EN EL MIN " + main.UnlockMinute + " · " + F(built) + " PALÉS (" + F(palletBoxes) + " CAJAS) · " + F(frames) + " VACÍOS ARMADOS ("
                + F(frames * 12) + " KG DE CHATARRA) · PICO EN MUELLE " + main.PeakDock.ToString("0.0", CultureInfo.InvariantCulture) + " POS. · "
                + (held / 60).ToString("0.0", CultureInfo.InvariantCulture) + " H DE PALÉ RETENIDO · " + dock.Crews.Count + " EQUIPO(S) · " + main.Ops.DockOrders + " ÓRDENES DE MUELLE");
            Line(mix.ToString());
            Line(Summary("PALETIZADO", main));
            Line(Summary("CONTROL (POLVORÍN)", control));
            Line(model.StatusText);
            Line(model.PositionsText);
            Line(model.ManifestText);
            Line(model.EmptyText);
            Line(model.SummaryText);
            Line(dashboard.DockText);
            double usPerTick = ticksMeasured > 0 ? elapsedUs / ticksMeasured : 0;
            double bytesPerTick = ticksMeasured > 0 ? (double)allocated / ticksMeasured : 0;
            Line("COSTE CON MUELLE DE EXPEDICIÓN: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO");

            report.Check("PALETIZADO: el muelle monta palés desde la autorización y arma los vacíos con chatarra", main.UnlockMinute > 0 && built > 0 && frames >= built);
            // 0.0.51: con la chatarra de ZI sostenido el control amplía antes el polvorín (más obras de almacén); el
            // paletizado se mide a la par en cajas expedidas (≥ 95 %) y por encima en polvorín y empaquetado topado.
            report.Check("PALETIZADO: las cajas expedidas del control (≥ 95 %) sin esperar en el polvorín", main.Boxes >= 0.95 * control.Boxes);
            report.Check("PALETIZADO: polvorín más vacío (llenado medio) y menos minutos de empaquetado topado por llenado",
                main.MagazineFillSum / main.Samples < control.MagazineFillSum / control.Samples && main.CappedMinutes < control.CappedMinutes);
            report.Check("PALETIZADO: el control suspende el paletizado (ningún palé)", control.Game.Context.Counters.Get(LogisticsCounters.Pallets) == 0 && !control.Game.Context.Services.Get<DockState>().Active);
            report.Check("PALETIZADO: panel, manifiesto y tablero muestran el muelle", model.Visible && model.PositionsText.Length > 0 && dashboard.DockText.StartsWith("MUELLE: ", StringComparison.Ordinal));
            report.Check("PALETIZADO: guardado a las 90 h idéntico a la partida gemela al cierre", reloadMatches && twin.Game.ComputeStateHash() == game.ComputeStateHash());
            report.Check("PALETIZADO: coste estable (< 50 µs y < 64 B por ciclo)", usPerTick < 50 && bytesPerTick < 64);

            // Secciones: dos copias del control a las 120 h con la zona común del polvorín colmada
            // de cajas de otros calibres; solo una reserva sección para las cajas de 7.62.
            var drillSaves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            drillSaves.Save(control.Game, SaveReason.Manual);
            SectionDrill plain = Drill(drillSaves, control.Game.Config, false);
            SectionDrill sectioned = Drill(drillSaves, control.Game.Config, true);
            Line("SECCIONES (POLVORÍN COLMADO, 6 H): SIN SECCIÓN " + F(plain.Delivered) + " CAJAS 7.62 · CON SECCIÓN " + Pct(sectioned.Granted)
                + " " + F(sectioned.Delivered) + " CAJAS 7.62 · HUECO PROPIO INICIAL " + F(sectioned.OwnRoom) + " CAJAS");
            Line(sectioned.Order);
            Line(sectioned.Panel);
            Line(sectioned.BlockText);
            report.Check("SECCIONES: con la zona común colmada, la sección mantiene la entrega de cajas de 7.62 y sin sección se detiene",
                plain.OwnRoom == 0 && plain.Delivered == 0 && sectioned.Granted > 0 && sectioned.Delivered > 0);
            report.Check("SECCIONES: alerta de zona común, panel y motivo de bloqueo citan la zona común",
                sectioned.CommonAlert && !plain.CommonAlert && sectioned.Panel.IndexOf("ZONA COMÚN", StringComparison.Ordinal) >= 0
                && sectioned.BlockText.StartsWith("ZONA COMÚN DE ", StringComparison.Ordinal));
            report.Check("SECCIONES: la reserva viaja en el guardado (hash idéntico tras recargar)", sectioned.ReloadMatches);
            main.Game.Dispose();
            twin.Game.Dispose();
            control.Game.Dispose();
        }

        /// <summary>Resultado de una copia del ejercicio de secciones.</summary>
        private sealed class SectionDrill
        {
            public double Granted;
            public double OwnRoom;
            public double Delivered;
            public bool CommonAlert;
            public bool ReloadMatches;
            public string Order = string.Empty;
            public string Panel = string.Empty;
            public string BlockText = string.Empty;
        }

        /// <summary>
        /// Carga una copia, reserva (o no) sección para las cajas de 7.62, pone en marcha su línea de
        /// empaquetado, colma la zona común con las demás cajas cerradas y deja correr 6 h sin
        /// operador ni convoyes.
        /// </summary>
        private static SectionDrill Drill(SaveGameService saves, GameConfig config, bool section)
        {
            LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), config);
            GameManager game = load.Game;
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            StorageState storage = game.Context.Services.Get<StorageState>();
            Stockpile stock = eco.Base;
            ItemId box762 = eco.Catalog.Require(ItemKeys.Box762);
            Facility magazine = stock.Layout.FacilityOf(box762);
            foreach (ProductionLine line in game.Context.Services.Get<LineState>().Lines)
            {
                if (line.Recipe != null && line.Recipe.Outputs[0].Item == box762 && !line.Enabled) game.Enqueue(new ToggleLineCommand(line.Key, true));
            }

            // 0.0.51: el ejercicio mide el almacenamiento, no la cola de fabricación. Si a las 120 h ninguna empaquetadora
            // lleva el utillaje de 7.62 (su cola puede tenerla en otro calibre), se anula la cola de una y se reequipa.
            LineState lineState = game.Context.Services.Get<LineState>();
            RecipeDefinition pack762 = game.Context.Services.Get<GameCatalog>().Recipes.Require("rec.auto.pack.762");
            if (!lineState.Lines.Any(l => l.Recipe != null && l.Recipe.Outputs[0].Item == box762))
            {
                ProductionLine pack = lineState.Lines.FirstOrDefault(l => l.Definition.Station == pack762.Station);
                if (pack != null)
                {
                    game.Enqueue(new ClearQueueCommand(pack.Key));
                    game.Enqueue(new RetoolLineCommand(pack.Key, pack762.Id));
                    if (!pack.Enabled) game.Enqueue(new ToggleLineCommand(pack.Key, true));
                    game.Step(1);
                }
            }

            // Y lleva material para las 6 h.
            double cycles = 6 * 3600 / Math.Max(1, pack762.Seconds);
            for (int i = 0; i < pack762.Inputs.Count; i++)
            {
                ItemAmount input = pack762.Inputs[i];
                double need = input.Amount * cycles - stock.Get(input.Item);
                if (need > 0) stock.Add(input.Item, Math.Min(need, stock.Free(input.Item)));
            }

            var result = new SectionDrill();
            if (section)
            {
                double used = stock.Get(box762) * magazine.MeasureOf(box762) / magazine.Capacity;
                var order = new SetStorageSectionCommand("loc.base", ItemKeys.Box762, used + 0.15);
                game.Enqueue(order);
                game.Step(1);
                result.Granted = order.Granted;
                result.Order = game.Context.Log.FindLatestContaining("SECCIÓN RESERVADA").Message ?? string.Empty;
            }

            string[] others = { ItemKeys.Box9, ItemKeys.Box556, ItemKeys.Box127, ItemKeys.BoxAT, ItemKeys.BoxMortar };
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (string key in others)
                {
                    ItemId item = eco.Catalog.Require(key);
                    if (stock.Layout.FacilityOf(item) != magazine) continue;
                    if (stock.BinFree(item) < stock.Free(item)) stock.SetCapacity(item, stock.Get(item) + stock.Free(item) + 1);
                    stock.Add(item, stock.Free(item));
                }
            }

            result.OwnRoom = Math.Floor(stock.Free(box762));
            double delivered = 0;
            game.Context.Events.Subscribe<ProductionCompleted>(e =>
            {
                if (e.ItemKey == ItemKeys.Box762) delivered += e.Amount;
            });
            game.Step(6 * 60 * game.Config.TicksPerSecond);
            result.Delivered = delivered;
            result.CommonAlert = storage.AlertOf(magazine.CommonAlertKey) != FillAlert.Clear;
            result.BlockText = stock.Layout.FacilityBlockText(eco.Catalog.Require(ItemKeys.Box9));
            var warehouses = new WarehouseModel();
            warehouses.Refresh(game);
            foreach (FacilityPanel panel in warehouses.Facilities)
            {
                if (panel.Name == magazine.Name) result.Panel = panel.Name + ": " + panel.SectionsText + " · " + panel.StatusText;
            }

            var saves2 = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            saves2.Save(game, SaveReason.Manual);
            LoadOutcome again = saves2.Load(cfg => Program.CreateGameUnstarted(cfg), game.Config);
            result.ReloadMatches = again.Status == LoadStatus.Loaded && again.Game.ComputeStateHash() == game.ComputeStateHash();
            again.Game.Dispose();
            game.Dispose();
            return result;
        }

        private static DockRun DockArm(ulong seed, bool palletize)
        {
            GameManager game = Program.CreateGame(seed);
            game.Start();
            var ops = new IndustryOperator(IndustryOperator.PlanUpTo(19)) { MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true, Palletize = palletize };
            return new DockRun { Game = game, Ops = ops };
        }

        /// <summary>Un minuto de campaña de una partida: operador, paso y convoy del Alto Mando cada 24 h.</summary>
        private static void StepArm(DockRun run, int minute, Action step)
        {
            GameManager game = run.Game;
            run.Ops.Decide(game);
            if (minute % (24 * 60) == 0)
            {
                double taken = Requisition(game);
                run.Boxes += taken;
                run.Convoys.Add(taken);
            }

            if (step != null) step();
            else game.Step(game.Config.TicksPerSecond);
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            Facility magazine = eco.Base.Layout.FacilityOf(eco.Catalog.Require(ItemKeys.Box9));
            Facility dock = eco.Base.Layout.FacilityOf(eco.Catalog.Require(ItemKeys.Pallet9));
            run.MagazineFillSum += magazine.Fill;
            run.PeakMagazine = Math.Max(run.PeakMagazine, magazine.Fill);
            run.PeakDock = Math.Max(run.PeakDock, dock.Used);
            run.Samples++;
            if (run.Ops.CapPaused > 0) run.CappedMinutes++;
            if (run.UnlockMinute < 0 && game.Context.Services.Get<UnlockState>().IsUnlocked(DockState.Unlock)) run.UnlockMinute = minute;
        }

        private static string Summary(string label, DockRun run)
        {
            GameManager game = run.Game;
            var convoys = new System.Text.StringBuilder();
            foreach (double c in run.Convoys) convoys.Append(convoys.Length > 0 ? "/" : string.Empty).Append(F(c));
            return label + ": " + F(run.Boxes) + " CAJAS EN 5 CONVOYES (" + convoys + ") · " + F(game.Context.Counters.Get(ProductionCounters.Rounds)) + " CARTUCHOS · "
                + F(game.Context.Counters.Get(ProductionCounters.Boxes)) + " CAJAS CERRADAS · POLVORÍN MEDIO " + Pct(run.MagazineFillSum / Math.Max(1, run.Samples))
                + ", PICO " + Pct(run.PeakMagazine) + " · " + run.CappedMinutes + " MIN DE EMPAQUETADO TOPADO · " + run.Ops.StorageWorks + " OBRAS DE ALMACÉN · "
                + F(game.Context.Counters.Get(ProductionCounters.Incidents)) + " ACCIDENTES";
        }
    }
}
