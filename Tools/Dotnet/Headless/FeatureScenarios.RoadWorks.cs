using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Map;
using Retaguardia.Logistics.Orders;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Logistics.Works;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int WorksDays = 6;

        /// <summary>Demanda desatendida acumulada de gasóleo (o del resto de artículos) en los seis puestos.</summary>
        private static double UnmetOf(GameManager g, bool fuel)
        {
            OutpostState outposts = g.Context.Services.Get<OutpostState>();
            ItemId fuelItem = outposts.Catalog.Items.Require(ItemKeys.Fuel);
            double total = 0;
            foreach (Outpost o in outposts.Outposts)
            {
                foreach (OutpostUpkeepLine line in o.Lines) if ((line.Item == fuelItem) == fuel) total += line.Unmet;
            }

            return total;
        }

        /// <summary>Litros diarios de gasóleo de rutina del catálogo en los seis puestos.</summary>
        private static double FuelRoutine(GameManager g)
        {
            OutpostState outposts = g.Context.Services.Get<OutpostState>();
            ItemId fuelItem = outposts.Catalog.Items.Require(ItemKeys.Fuel);
            double total = 0;
            foreach (Outpost o in outposts.Outposts)
            {
                for (int i = 0; i < o.Sector.Upkeep.Count; i++) if (o.Sector.Upkeep[i].Item == fuelItem) total += o.Sector.Upkeep[i].Amount;
            }

            return total;
        }

        /// <summary>Demanda desatendida acumulada por puesto y artículo, de mayor a menor.</summary>
        private static string UnmetByItem(GameManager g)
        {
            OutpostState outposts = g.Context.Services.Get<OutpostState>();
            var parts = new List<KeyValuePair<string, double>>();
            foreach (Outpost o in outposts.Outposts)
            {
                foreach (OutpostUpkeepLine line in o.Lines)
                {
                    if (line.Unmet > 0.5) parts.Add(new KeyValuePair<string, double>(o.Callsign + " " + outposts.Catalog.Items[line.Item].Abbreviation, line.Unmet));
                }
            }

            parts.Sort((x, y) => y.Value.CompareTo(x.Value));
            return parts.Count == 0 ? "NINGUNO" : string.Join(", ", parts.Take(6).Select(kv => kv.Key + " " + F(kv.Value)));
        }

        /// <summary>
        /// 0.0.37: vías secundarias y obras de vías en flujo real. Dos campañas de seis días con la
        /// misma semilla, la misma flota (dotación inicial más una cisterna y un camión), el patio de
        /// acopio ampliado (+300 % de granel) y el mismo sostenimiento por doce órdenes permanentes:
        /// la columna SIN OBRAS no ordena ninguna obra; la columna CON OBRAS, cada 3 h con la
        /// reposición del Alto Mando, rellena la cola por prioridad (embalse, travesía norte,
        /// graveras, dunas, viaducto y después los afirmados) y compra la SECCIÓN DE ZAPADORES
        /// ADICIONAL y la MAQUINARIA DE OBRA PESADA en cuanto hay material. Mide vías
        /// abiertas, obras terminadas, ataques, hallazgos, tiempos nominales a los puestos, minutos-
        /// convoy por vías secundarias, entregas y demanda desatendida; comprueba el panel, el plano,
        /// la gemela guardada a mitad de obra y el coste por ciclo.
        /// </summary>
        private static void RoadWorks(Report report, ulong seed)
        {
            GameManager plain = Program.CreateGame(seed);
            plain.Start();
            GameManager works = Program.CreateGame(seed);
            works.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            // Patio de acopio ampliado (+300 %) en las tres campañas: caben los lotes de material de las obras grandes.
            var yard = new[] { new StatModifier("storage.cap.bulk", ModifierKind.Percent, 3.0) };
            foreach (GameManager g in new[] { plain, works, twin })
            {
                g.Context.Modifiers.SetSource("scenario.yard", yard);
                g.Step(1);
            }

            var builds = new Dictionary<GameManager, bool> { [plain] = false, [works] = true, [twin] = true };
            var secondaryMinutes = new Dictionary<GameManager, int> { [plain] = 0, [works] = 0 };
            int tps = works.Config.TicksPerSecond;
            RouteNetworkState wn = works.Context.Services.Get<RouteNetworkState>();
            RouteNetworkState pn = plain.Context.Services.Get<RouteNetworkState>();
            Dictionary<string, double> nominalBefore = NominalHours(wn, 55);
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;
            var ordersPlaced = new List<string>();

            for (int minute = 1; minute <= WorksDays * 1440; minute++)
            {
                foreach (GameManager g in new[] { plain, works, twin })
                {
                    List<string> placed = WorksActionsOf(g, minute, builds[g]);
                    if (g == works) ordersPlaced.AddRange(placed);
                }

                plain.Step(tps);
                works.Step(tps);
                twin.Step(tps);
                foreach (GameManager g in new[] { plain, works })
                {
                    foreach (Convoy c in g.Context.Services.Get<ConvoyState>().Convoys)
                    {
                        if (c.Moving && c.Leg != null && c.Leg.Definition.Secondary) secondaryMinutes[g]++;
                    }
                }

                if (!reloaded && minute >= 2 * 1440)
                {
                    RoadWorksState tw = twin.Context.Services.Get<RoadWorksState>();
                    RoadWork mid = tw.Works.FirstOrDefault(w => w.Ordered && w.Working && w.Fraction > 0.2 && w.Fraction < 0.8);
                    if (mid != null || minute >= (WorksDays - 1) * 1440)
                    {
                        reloaded = true;
                        reloadMinute = minute;
                        reloadState = mid != null
                            ? mid.Name + " AL " + F(Math.Round(mid.Fraction * 100)) + " % · " + tw.OrderedCount + " EN COLA · " + tw.TotalCompleted + " TERMINADAS"
                            : "SIN OBRA A MITAD";
                        var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                        saves.Save(twin, SaveReason.Manual);
                        // El patio ampliado no es estado de partida: se reaplica al construir la gemela, antes de restaurar.
                        LoadOutcome load = saves.Load(cfg =>
                        {
                            GameManager fresh = Program.CreateGameUnstarted(cfg);
                            fresh.Context.Modifiers.SetSource("scenario.yard", yard);
                            return fresh;
                        }, twin.Config);
                        RoadWorksState restored = load.Game != null ? load.Game.Context.Services.Get<RoadWorksState>() : null;
                        bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                        bool sameHash = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                        bool sameWork = mid != null && restored != null && Math.Abs(restored.Find(mid.Id).Progress - mid.Progress) < 1e-9
                            && restored.PositionOf(restored.Find(mid.Id)) == tw.PositionOf(mid);
                        reloadMatches = loaded && sameHash && sameWork;
                        if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA") + (sameWork ? string.Empty : " · OBRA DISTINTA");
                        twin.Dispose();
                        twin = load.Game;
                        builds[twin] = true;
                    }
                }
            }

            RoadWorksState ws = works.Context.Services.Get<RoadWorksState>();
            RoadWorksState ps = plain.Context.Services.Get<RoadWorksState>();
            Dictionary<string, double> nominalWorks = NominalHours(wn, 55);
            Dictionary<string, double> nominalPlain = NominalHours(pn, 55);
            OrderSummary sp = Summarize(plain);
            OrderSummary sw = Summarize(works);
            Line("DESATENDIDO POR ARTÍCULO: SIN OBRAS " + UnmetByItem(plain) + " · CON OBRAS " + UnmetByItem(works));
            double kgPlain = plain.Context.Counters.Get(LogisticsCounters.DeliveredKg);
            double kgWorks = works.Context.Counters.Get(LogisticsCounters.DeliveredKg);
            MapIncidentLog wlog = works.Context.Services.Get<MapIncidentLog>();
            List<RouteWeakPoint> weakWorks = RouteRedundancy.WeakPoints(wn);
            List<RouteWeakPoint> weakPlain = RouteRedundancy.WeakPoints(pn);

            Line("SIN OBRAS: " + ps.TotalCompleted + " OBRAS · " + pn.UnopenedCount + " VÍAS SECUNDARIAS SIN ABRIR · " + F(secondaryMinutes[plain]) + " MIN-CONVOY POR VÍAS SECUNDARIAS");
            Line("CON OBRAS: " + ws.TotalCompleted + " OBRAS TERMINADAS (" + ws.TotalOpened + " APERTURAS) · " + ws.OrderedCount + " EN COLA · " + wn.UnopenedCount
                + " VÍAS SIN ABRIR · " + F(secondaryMinutes[works]) + " MIN-CONVOY POR VÍAS SECUNDARIAS · " + wn.Engineers + " SECCIONES DE ZAPADORES");
            Line("ÓRDENES CURSADAS (OBRAS Y MEJORAS): " + string.Join(", ", ordersPlaced));
            Line("ATAQUES A OBRAS " + ws.TotalAttacks + " (" + F(Math.Round(ws.TotalLostMinutes / 60, 1)) + " H PERDIDAS) · HALLAZGOS DE RECONOCIMIENTO " + ws.TotalFindings
                + " · INCIDENCIAS 'ATAQUE A OBRA' EN EL PLANO " + wlog.Total(MapIncidentKind.WorksAttack));
            Line("TIEMPO NOMINAL A 55 KM/H (INICIO → SIN OBRAS / CON OBRAS): " + string.Join(" · ", nominalBefore.Keys.Select(k =>
                k + " " + RouteNetworkSystem.Hours(nominalBefore[k] * 60) + " → " + RouteNetworkSystem.Hours(nominalPlain[k] * 60) + " / " + RouteNetworkSystem.Hours(nominalWorks[k] * 60))));
            Line("PUNTOS ÚNICOS DE FALLO AL CIERRE: SIN OBRAS " + weakPlain.Count + " · CON OBRAS " + weakWorks.Count);
            Line("ENTREGADO: SIN OBRAS " + F(Math.Round(kgPlain / 1000, 1)) + " T · CON OBRAS " + F(Math.Round(kgWorks / 1000, 1)) + " T");
            Line("SOSTENIMIENTO SIN OBRAS: " + sp.Text);
            Line("SOSTENIMIENTO CON OBRAS: " + sw.Text);
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);
            var model = new RoadWorksModel();
            model.Refresh(works);
            Line(model.StatusText);
            Line(model.EngineersText);
            Line(model.RedundancyText);
            foreach (RoadWorkRow row in model.Rows.Where(r => r.Status != RoadWorkStatus.Planned).Take(8)) Line("  " + row.Title + ": " + row.StateText);
            foreach (RoadWorkRow row in model.Rows.Where(r => r.Status == RoadWorkStatus.Planned).Take(3)) Line("  " + row.Title + ": " + row.StateText + " · " + row.ImpactText);
            Line(model.SummaryText);
            foreach (string fragment in new[] { "VÍA SECUNDARIA ABIERTA AL TRÁFICO", "ITINERARIOS MEJORADOS", "AFIRMADO TERMINADO", "RECONOCIMIENTO DE", "PARTE DE OBRAS DE VÍAS" })
            {
                Line(works.Log.FindLatestContaining(fragment).Message ?? "SIN MENSAJE: " + fragment);
            }

            var map = new LogisticsMapModel();
            map.Refresh(works);
            int unopenedMarks = map.Edges.Count(e => e.Unopened);
            var routesModel = new RouteMapModel();
            routesModel.Refresh(works);

            report.Check("OBRAS: con obras se abren al menos cuatro vías secundarias y se terminan seis obras; sin obras ninguna",
                ws.TotalOpened >= 4 && ws.TotalCompleted >= 6 && ps.TotalCompleted == 0 && pn.UnopenedCount == 5 && wn.UnopenedCount == 5 - ws.TotalOpened && wn.Engineers == 2 && pn.Engineers == 1);
            report.Check("OBRAS: contadores de campaña coherentes con el estado (terminadas, aperturas, ataques, hallazgos e incidencias del plano)",
                works.Context.Counters.Get(LogisticsCounters.WorksCompleted) == ws.TotalCompleted && works.Context.Counters.Get(LogisticsCounters.WorksOpened) == ws.TotalOpened
                && works.Context.Counters.Get(LogisticsCounters.WorksAttacks) == ws.TotalAttacks && works.Context.Counters.Get(LogisticsCounters.WorksFindings) == ws.TotalFindings
                && wlog.Total(MapIncidentKind.WorksAttack) == ws.TotalAttacks && ws.Works.Sum(w => w.Attacks) == ws.TotalAttacks);
            report.Check("RED: la carretera del embalse acorta el tiempo nominal a CE y ningún puesto empeora",
                wn.Edge("rt.reservoir").Opened && nominalWorks["CE"] < nominalPlain["CE"] - 0.05 && nominalBefore.Keys.All(k => nominalWorks[k] <= nominalPlain[k] + 1e-9));
            report.Check("CONVOYES: el tráfico usa las vías abiertas (más de 300 minutos-convoy por vías secundarias; ninguno sin obras)",
                secondaryMinutes[works] > 300 && secondaryMinutes[plain] == 0);
            // Las obras pagan gasóleo del mismo depósito que despacha las cisternas: compiten con el sostenimiento.
            // 0.0.87: con la asignación de rutina recalibrada al fuego medido, la demanda desatendida de cajas cae a un tercio y el
            // gasóleo de las obras pesa más en el total: la competencia se mide en el propio gasóleo, contra el gasóleo de rutina de
            // la campaña (5 %), y el resto de artículos conserva el margen del 10 %.
            double fuelPlain = UnmetOf(plain, true), fuelWorks = UnmetOf(works, true);
            double restPlain = UnmetOf(plain, false), restWorks = UnmetOf(works, false);
            double fuelRoutine = FuelRoutine(works) * WorksDays;
            Line("GASÓLEO DESATENDIDO: SIN OBRAS " + F(fuelPlain) + " L · CON OBRAS " + F(fuelWorks) + " L · RUTINA DE LA CAMPAÑA " + F(fuelRoutine)
                 + " L · RESTO DE ARTÍCULOS " + F(restPlain) + " → " + F(restWorks));
            report.Check("CONVOYES: las obras compiten por el gasóleo de Base Central, pero las entregas no caen por debajo del 90 %, el gasóleo desatendido de más no pasa del 5 % de la rutina y el resto no sube más de un 10 %",
                kgWorks >= kgPlain * 0.9 && fuelWorks - fuelPlain <= 0.05 * fuelRoutine && restWorks <= restPlain * 1.10 + 1);
            report.Check("PANEL Y PLANO: panel con el catálogo y la cola; el plano marca las vías sin abrir y el control de rutas las cuenta",
                model.Visible && model.Rows.Count == 13 && model.Rows.Count(r => r.Status == RoadWorkStatus.Done) == ws.TotalCompleted
                && unopenedMarks == wn.UnopenedCount && routesModel.Edges.Count(e => e.Unopened) == wn.UnopenedCount && model.StatusText.StartsWith("OBRAS DE VÍAS: ", StringComparison.Ordinal));
            report.Check("OBRAS: gemela guardada a mitad de obra, idéntica hasta el final",
                reloadMatches && works.ComputeStateHash() == twin.ComputeStateHash());

            long measured = tps * 600L;
            var watchModel = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) new RoadWorksModel().Refresh(twin);

            watchModel.Stop();
            double msRefresh = watchModel.Elapsed.TotalMilliseconds / 20;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            twin.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON OBRAS EN CURSO Y 12 ÓRDENES PERMANENTES: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO · REFRESCO COMPLETO DEL PANEL (IMPACTOS RECALCULADOS) "
                + msRefresh.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
            // Desde 0.0.50 el gasto de munición de las guarniciones cansadas mueve más órdenes y convoyes en la ventana
            // medida. Las órdenes en espera y sus reintentos de despacho, el seguimiento de la red de radio y la consulta
            // de avisos de los convoyes en marcha ya no asignan memoria cada minuto: el presupuesto vuelve a 96 B por ciclo.
            report.Check("OBRAS: coste estable (< 60 µs y < 96 B por ciclo; refresco completo del panel < 25 ms)", usPerTick < 60 && bytesPerTick < 96 && msRefresh < 25);
            plain.Dispose();
            works.Dispose();
            twin.Dispose();
        }

        /// <summary>Tiempo nominal (sin bloqueos ni degradaciones) de Base Central a cada puesto por las vías abiertas y no cerradas.</summary>
        private static Dictionary<string, double> NominalHours(RouteNetworkState network, double kmh)
        {
            var best = new Dictionary<RouteNodeDefinition, double> { [network.Base] = 0 };
            var open = new List<RouteNodeDefinition> { network.Base };
            var done = new HashSet<RouteNodeDefinition>();
            while (open.Count > 0)
            {
                RouteNodeDefinition node = open.OrderBy(n => best[n]).First();
                open.Remove(node);
                if (!done.Add(node)) continue;
                foreach (RouteEdgeState e in network.Edges)
                {
                    if (!e.Opened || e.Closed) continue;
                    RouteNodeDefinition other = e.Definition.From == node ? e.Definition.To : e.Definition.To == node ? e.Definition.From : null;
                    if (other == null || done.Contains(other)) continue;
                    double h = best[node] + e.Definition.DistanceKm / (kmh * RoadClasses.SpeedFactor(e.Road));
                    double current;
                    if (best.TryGetValue(other, out current) && current <= h) continue;
                    best[other] = h;
                    open.Add(other);
                }
            }

            var result = new Dictionary<string, double>();
            foreach (var o in network.Outposts) result[o.Node.Callsign] = best.TryGetValue(o.Node, out double v) ? v : double.PositiveInfinity;
            return result;
        }

        /// <summary>
        /// Minuto 1: centro de rutas, línea de gasóleo, órdenes permanentes, obras de vías y material.
        /// Minuto 2: una cisterna y un camión. Minuto 3: palés y gasóleo de Base Central a cada puesto
        /// y, con obras, la sección de zapadores adicional y las aperturas. Cada 3 h, el Alto Mando
        /// repone palés, chatarra, repuestos, explosivo, cajas de 7,62 y gasóleo y, con obras, se
        /// rellena la cola. Devuelve las obras ordenadas en el minuto.
        /// </summary>
        private static List<string> WorksActionsOf(GameManager g, int minute, bool build)
        {
            var placed = new List<string>();
            FleetState fleet = g.Context.Services.Get<FleetState>();
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            GameCatalog catalog = g.Context.Services.Get<GameCatalog>();
            Stockpile stock = eco.Base;
            if (minute == 1)
            {
                UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently("unl.lines.diesel");
                unlocks.GrantSilently(RouteOrderState.Unlock);
                unlocks.GrantSilently(RoadWorksState.Unlock);
                WorksResupply(g, catalog, stock, fleet);
                return placed;
            }

            if (minute == 2)
            {
                g.Enqueue(new OrderVehicleCommand("veh.tanker"));
                g.Enqueue(new OrderVehicleCommand("veh.truck6x6"));
                return placed;
            }

            if (minute == 3)
            {
                foreach (SectorDefinition sector in catalog.Sectors)
                {
                    g.Enqueue(new CreateRouteOrderCommand(string.Empty, sector.Id, ConvoyKind.Pallets));
                    g.Enqueue(new CreateRouteOrderCommand(string.Empty, sector.Id, ConvoyKind.Fuel));
                }

                return placed;
            }

            if (minute % 180 == 4)
            {
                WorksResupply(g, catalog, stock, fleet);
                if (!build) return placed;
                RoadWorksState state = g.Context.Services.Get<RoadWorksState>();
                UpgradeState upgrades = g.Context.Services.Get<UpgradeState>();
                // Las órdenes se ejecutan en el orden de la cola de mando: se lleva la cuenta del material
                // que queda para no cursar órdenes que no se pueden pagar.
                var budget = new Dictionary<int, double>();
                bool Afford(ItemBundle cost)
                {
                    for (int i = 0; i < cost.Count; i++)
                    {
                        double have;
                        if (!budget.TryGetValue(cost[i].Item.Index, out have)) have = stock.Get(cost[i].Item);
                        if (have + 1e-9 < cost[i].Amount) return false;
                    }

                    for (int i = 0; i < cost.Count; i++)
                    {
                        double have;
                        if (!budget.TryGetValue(cost[i].Item.Index, out have)) have = stock.Get(cost[i].Item);
                        budget[cost[i].Item.Index] = have - cost[i].Amount;
                    }

                    return true;
                }

                if (upgrades.GetLevel("upg.roads.sappers") < 1 && Afford(upgrades.Evaluate("upg.roads.sappers", stock).Cost))
                {
                    g.Enqueue(new PurchaseUpgradeCommand("upg.roads.sappers"));
                    placed.Add("upg.roads.sappers");
                }

                int free = RoadWorksState.MaxOrdered - state.OrderedCount;
                foreach (string id in WorksPriority)
                {
                    if (free <= 0) break;
                    RoadWork w = state.Find(id);
                    if (w == null || w.Status != RoadWorkStatus.Planned) continue;
                    if (RoadWorksModel.BlockOf(g.Context, state, eco, w).Length > 0 || !Afford(w.Definition.Cost)) continue;
                    g.Enqueue(new OrderRoadWorkCommand(id));
                    placed.Add(id);
                    free--;
                }

                if (upgrades.GetLevel("upg.roads.sappers") >= 1 && upgrades.GetLevel("upg.roads.plant") < 1 && Afford(upgrades.Evaluate("upg.roads.plant", stock).Cost))
                {
                    g.Enqueue(new PurchaseUpgradeCommand("upg.roads.plant"));
                    placed.Add("upg.roads.plant");
                }
            }

            return placed;
        }

        /// <summary>Prioridad de obras de la campaña CON OBRAS (sin puestos de control: no hay secciones de escolta).</summary>
        private static readonly string[] WorksPriority =
        {
            "rw.reservoir.open", "rw.north_cross.open", "rw.gravel.open", "rw.dunes.open", "rw.viaduct.open",
            "rw.canal.pave", "rw.riverside.pave", "rw.gravel.pave", "rw.salt.pave",
        };

        private static void WorksResupply(GameManager g, GameCatalog catalog, Stockpile stock, FleetState fleet)
        {
            string[] keys =
            {
                ItemKeys.Pallet762, ItemKeys.Pallet9, ItemKeys.Pallet556, ItemKeys.Pallet127, ItemKeys.PalletAT, ItemKeys.PalletMortar,
                ItemKeys.SpareParts, ItemKeys.Scrap, ItemKeys.Explosive, ItemKeys.Box762, "cmp.bearing", "cmp.filter",
            };
            foreach (string key in keys)
            {
                ItemId item = catalog.Items.Require(key);
                stock.SetAmount(item, stock.EffectiveCapacity(item));
            }

            stock.SetAmount(fleet.FuelItem, stock.EffectiveCapacity(fleet.FuelItem));
        }
    }
}
