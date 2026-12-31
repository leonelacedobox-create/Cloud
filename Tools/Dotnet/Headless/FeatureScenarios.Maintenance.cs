using System;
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
        /// 0.0.16: 120 h del plan completo de la fase 2, con un convoy de requisa cada hora que
        /// retira las cajas cerradas, con el jefe de taller (mantenimiento
        /// automático al 70 % y repuestos fabricados con antelación) frente a dos partidas de
        /// control: mantenimiento solo por orden del mando (el desgaste corre hasta la avería) y
        /// política por defecto sin puesto de taller (los repuestos iniciales se agotan). Mide
        /// averías, minutos-línea parados por avería o mantenimiento, espera de repuestos, la
        /// contabilidad de repuestos, la producción, la continuidad tras guardar a las 90 h y el coste.
        /// </summary>
        private static void Maintenance(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            game.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            GameManager orderOnly = Program.CreateGame(seed);
            orderOnly.Start();
            GameManager noWorkshop = Program.CreateGame(seed);
            noWorkshop.Start();
            var ops = new IndustryOperator(IndustryOperator.PlanUpTo(15)) { MagazineThreshold = 0.5, SaveForMagazine = true };
            var twinOps = new IndustryOperator(IndustryOperator.PlanUpTo(15)) { MagazineThreshold = 0.5, SaveForMagazine = true };
            var orderOps = new IndustryOperator(IndustryOperator.PlanUpTo(15)) { MagazineThreshold = 0.5, SaveForMagazine = true, MaintenancePolicy = 0 };
            var bareOps = new IndustryOperator(IndustryOperator.PlanUpTo(15)) { MagazineThreshold = 0.5, SaveForMagazine = true, ManageMaintenance = false };
            int tps = game.Config.TicksPerSecond;
            var managed = new WearTally();
            var order = new WearTally();
            var bare = new WearTally();
            bool reloadMatches = false;
            long ticksMeasured = 0, allocated = 0;
            double elapsedUs = 0;
            LineState lines = game.Context.Services.Get<LineState>();

            for (int minute = 1; minute <= 120 * 60; minute++)
            {
                ops.Decide(game);
                twinOps.Decide(twin);
                orderOps.Decide(orderOnly);
                bareOps.Decide(noWorkshop);
                if (minute % 60 == 0)
                {
                    managed.Boxes += Requisition(game);
                    Requisition(twin);
                    order.Boxes += Requisition(orderOnly);
                    bare.Boxes += Requisition(noWorkshop);
                    foreach (GameManager g in new[] { game, twin, orderOnly, noWorkshop }) SupplyFront(g);
                }

                // 0.0.86: el centro de convoyes abre con la primera línea; desde el enlace, los partes periódicos de la cadena
                // logística (cada 10 min, cada hora, cada 24 h) entran en la medición: se mide la media de 6 h, no una hora suelta.
                if (minute > 100 * 60 && minute <= 106 * 60)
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
                orderOnly.Step(tps);
                noWorkshop.Step(tps);
                managed.Sample(lines);
                order.Sample(orderOnly.Context.Services.Get<LineState>());
                bare.Sample(noWorkshop.Context.Services.Get<LineState>());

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

            managed.Close(game);
            order.Close(orderOnly);
            bare.Close(noWorkshop);
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                ProductionLine l = lines.Lines[i];
                if (!l.Definition.HasWear) continue;
                Line(l.Callsign + " · " + l.Definition.Name + " · " + l.Machines + " MÁQ · DESGASTE " + Pct(l.Wear) + " · " + l.Maintenances
                    + " MANTENIMIENTOS · " + l.Breakdowns + " AVERÍAS · " + F(l.PartsUsed) + " REPUESTOS · AUTO " + (l.MaintenancePolicy > 0 ? Pct(l.MaintenancePolicy) : "NO"));
            }

            var model = new LinesModel();
            model.Refresh(game);
            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(game);
            string wearCard = string.Empty;
            for (int i = 0; i < model.Cards.Count; i++)
            {
                if (!string.IsNullOrEmpty(model.Cards[i].WearLine))
                {
                    wearCard = model.Cards[i].WearLine;
                    break;
                }
            }

            managed.Print("GESTIONADA");
            order.Print("SOLO POR ORDEN");
            bare.Print("SIN TALLER");
            Line("OPERADOR: " + ops.PolicyOrders + "/" + orderOps.PolicyOrders + " ÓRDENES DE POLÍTICA · OBRAS DE PRODUCCIÓN " + ops.Upgrades + "/" + orderOps.Upgrades + "/" + bareOps.Upgrades);
            Line(wearCard);
            Line(dashboard.LinesText);
            double usPerTick = ticksMeasured > 0 ? elapsedUs / ticksMeasured : 0;
            double bytesPerTick = ticksMeasured > 0 ? (double)allocated / ticksMeasured : 0;
            Line("COSTE CON " + lines.Lines.Count + " LÍNEAS CON DESGASTE: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO");

            report.Check("TALLER: desgaste acumulado y mantenimientos preventivos automáticos con repuestos", managed.Maintenances >= 10 && managed.PartsUsed > 0 && managed.MeanWear < 0.7);
            report.Check("TALLER: solo por orden el desgaste corre hasta la avería (≥ ×3 averías)",
                order.Maintenances == 0 && order.Breakdowns >= 3 * Math.Max(1, managed.Breakdowns) && order.MeanWear > managed.MeanWear);
            report.Check("TALLER: el mantenimiento preventivo para menos que las averías (minutos-línea fuera de servicio < control)",
                managed.OutMinutes < order.OutMinutes);
            report.Check("TALLER: el mantenimiento rinde más cartuchos que dejar correr el desgaste", managed.Rounds > order.Rounds);
            report.Check("TALLER: sin puesto de taller los repuestos se agotan y el mantenimiento se aplaza",
                bare.Deferred && bare.WaitingMinutes > 0 && bare.Rounds < managed.Rounds);
            report.Check("TALLER: contabilidad exacta (contadores = suma de líneas) en las tres partidas", managed.Consistent && order.Consistent && bare.Consistent);
            report.Check("TALLER: ficha y tablero muestran el desgaste", wearCard.StartsWith("DESGASTE", StringComparison.Ordinal) && dashboard.LinesText.Contains("DESGASTE MEDIO"));
            report.Check("TALLER: guardado a las 90 h idéntico a la partida gemela al cierre", reloadMatches && twin.ComputeStateHash() == game.ComputeStateHash());
            report.Check("TALLER: coste estable (< 50 µs y < 64 B por ciclo)", usPerTick < 50 && bytesPerTick < 64);
            game.Dispose();
            twin.Dispose();
            orderOnly.Dispose();
            noWorkshop.Dispose();
        }

        /// <summary>
        /// Sostenimiento del frente por el Alto Mando en los bancos de pruebas de industria (0.0.86). El
        /// centro de convoyes abre con la primera línea y las primeras cajas, y desde el enlace los puestos
        /// avanzados consumen; estos bancos no despachan convoyes, así que el Alto Mando repone cada depósito
        /// de puesto a su capacidad y el frente desabastecido no entra en la medición de la fábrica.
        /// </summary>
        private static void SupplyFront(GameManager game)
        {
            Logistics.Outposts.OutpostState outposts;
            if (!game.Context.Services.TryGet(out outposts) || !Logistics.Outposts.OutpostSystem.IsActive(game.Context)) return;
            foreach (Logistics.Outposts.Outpost o in outposts.Outposts)
            {
                if (o.Fallen) continue;
                foreach (Logistics.Outposts.OutpostUpkeepLine line in o.Lines)
                {
                    double room = o.Stock.Capacity(line.Item) - o.Stock.Get(line.Item);
                    if (room > 1e-9) o.Stock.Add(line.Item, room);
                }
            }
        }

        /// <summary>
        /// Convoy de requisa horario: retira todas las cajas cerradas de la base. Sustituye a la
        /// demanda del frente (fase 3) para que las líneas trabajen sin tope y el desgaste cuente.
        /// </summary>
        private static double Requisition(GameManager game)
        {
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            Logistics.Dock.DockState dock;
            game.Context.Services.TryGet(out dock);
            double taken = 0;
            for (int i = 0; i < eco.Catalog.Count; i++)
            {
                ItemDefinition item = eco.Catalog[i];
                ItemId id = eco.Catalog.Require(item.Id);
                if (item.Category == ItemCategory.Supply)
                {
                    taken += eco.Base.Get(id);
                }
                else if (item.Category == ItemCategory.Cargo && dock != null)
                {
                    // Desde 0.0.19 el convoy carga también los palés del muelle (cuentan sus cajas).
                    Logistics.Dock.PalletRule rule = dock.RuleForPallet(id);
                    taken += eco.Base.Get(id) * (rule != null ? rule.BoxesPerPallet : 0);
                }
                else
                {
                    continue;
                }

                eco.Base.SetAmount(id, 0);
            }

            return taken;
        }

        private static string Pct(double fraction) => Math.Round(fraction * 100).ToString("0", CultureInfo.InvariantCulture) + "%";

        /// <summary>Minutos-línea por estado de servicio y cierre contable de una partida.</summary>
        private sealed class WearTally
        {
            public long BrokenMinutes;
            public long ServiceMinutes;
            public long WaitingMinutes;
            public int Breakdowns;
            public int Maintenances;
            public double PartsUsed;
            public double MeanWear;
            public double Rounds;
            public bool Consistent;
            public bool Deferred;
            public double Boxes;

            public long OutMinutes => BrokenMinutes + ServiceMinutes;

            public void Sample(LineState lines)
            {
                for (int i = 0; i < lines.Lines.Count; i++)
                {
                    ProductionLine l = lines.Lines[i];
                    if (l.Broken) BrokenMinutes++;
                    else if (l.InService) ServiceMinutes++;
                    if (!l.InService && (l.Broken || (l.MaintenancePolicy > 0 && l.Wear >= l.MaintenancePolicy && l.PartsShortReported))) WaitingMinutes++;
                }
            }

            public void Close(GameManager game)
            {
                LineState lines = game.Context.Services.Get<LineState>();
                int wearing = 0;
                double wear = 0, parts = 0;
                int breakdowns = 0, maintenances = 0;
                for (int i = 0; i < lines.Lines.Count; i++)
                {
                    ProductionLine l = lines.Lines[i];
                    breakdowns += l.Breakdowns;
                    maintenances += l.Maintenances;
                    parts += l.PartsUsed;
                    if (!l.Definition.HasWear) continue;
                    wearing++;
                    wear += l.Wear;
                }

                Breakdowns = breakdowns;
                Maintenances = maintenances;
                PartsUsed = parts;
                MeanWear = wearing > 0 ? wear / wearing : 0;
                Rounds = game.Context.Counters.Get(ProductionCounters.Rounds);
                Consistent = Math.Abs(game.Context.Counters.Get(ProductionCounters.PartsUsed) - parts) < 1e-6
                    && Math.Abs(game.Context.Counters.Get(ProductionCounters.Breakdowns) - breakdowns) < 1e-6
                    && Math.Abs(game.Context.Counters.Get(ProductionCounters.Maintenances) - maintenances) < 1e-6;
                Deferred = game.Log.FindLatestContaining("POR FALTA DE REPUESTOS").IsValid || game.Log.FindLatestContaining("SIN REPUESTOS").IsValid;
            }

            public void Print(string label)
            {
                Line(label + ": " + Breakdowns + " AVERÍAS · " + Maintenances + " MANTENIMIENTOS · " + F(PartsUsed) + " REPUESTOS · DESGASTE MEDIO "
                    + Pct(MeanWear) + " · FUERA DE SERVICIO " + OutMinutes + " MIN-LÍNEA (AVERÍA " + BrokenMinutes + ", MANTENIMIENTO " + ServiceMinutes
                    + ") · ESPERA DE REPUESTOS " + WaitingMinutes + " MIN-LÍNEA · CARTUCHOS " + F(Rounds) + " · CAJAS REQUISADAS " + F(Boxes));
            }
        }
    }
}
