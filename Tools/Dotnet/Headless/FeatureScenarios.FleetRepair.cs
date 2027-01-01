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
using Retaguardia.Logistics.Orders;
using Retaguardia.Logistics.Repair;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int RepairDays = 12;

        /// <summary>
        /// 0.0.35: desgaste de la flota y taller del parque móvil en flujo real. Dos campañas de
        /// doce días con la misma semilla, la misma flota (dotación inicial más una cisterna y un
        /// camión), firmes degradados (desgaste ×4) y el mismo sostenimiento por doce órdenes
        /// permanentes con los riesgos de catálogo: la columna SIN TALLER no envía nunca una unidad al taller; la columna CON TALLER
        /// fija en el minuto 3 la reparación automática por debajo del 60 % y las revisiones vencidas
        /// automáticas. El Alto Mando repone cada 3 h palés, repuestos, chatarra, rodamientos, filtros
        /// y gasóleo en las dos. Mide chasis medio, unidades fuera de revisión y de servicio, averías,
        /// entregas y demanda desatendida; comprueba los trabajos del taller, el panel y el tablero, la
        /// gemela guardada con un vehículo en el foso y el coste por ciclo.
        /// </summary>
        private static void FleetRepair(Report report, ulong seed)
        {
            GameManager plain = Program.CreateGame(seed);
            plain.Start();
            GameManager shop = Program.CreateGame(seed);
            shop.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            // Firmes degradados por el deshielo y el tráfico pesado: desgaste del parque ×4 en las tres campañas. Frente de alta
            // intensidad (0.0.87): consumo de rutina de los puestos ×5, el volumen de convoyes para el que se diseñó el banco antes de
            // recalibrar la asignación de rutina al fuego medido.
            var terrain = new[] { new StatModifier(StatKeys.FleetWear, ModifierKind.Multiply, 4), new StatModifier(StatKeys.OutpostUpkeep, ModifierKind.Multiply, 5) };
            foreach (GameManager g in new[] { plain, shop, twin })
            {
                g.Context.Modifiers.SetSource("scenario.terrain", terrain);
                g.Step(1);
            }

            var workshop = new Dictionary<GameManager, bool> { [plain] = false, [shop] = true, [twin] = true };
            var wear = new Dictionary<GameManager, WearTrack> { [plain] = new WearTrack(), [shop] = new WearTrack() };
            int tps = shop.Config.TicksPerSecond;
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;

            for (int minute = 1; minute <= RepairDays * 1440; minute++)
            {
                foreach (GameManager g in new[] { plain, shop, twin }) RepairActionsOf(g, minute, workshop[g]);
                plain.Step(tps);
                shop.Step(tps);
                twin.Step(tps);
                if (minute % 60 == 0)
                {
                    wear[plain].Sample(plain);
                    wear[shop].Sample(shop);
                }

                if (!reloaded && minute >= 2 * 1440)
                {
                    RepairState tr = twin.Context.Services.Get<RepairState>();
                    RepairJob inBay = tr.Jobs.FirstOrDefault(j => j.Started && j.Progress > 0.2 && j.Progress < 0.8);
                    if (inBay != null || minute >= (RepairDays - 1) * 1440)
                    {
                        reloaded = true;
                        reloadMinute = minute;
                        reloadState = inBay != null
                            ? inBay.Callsign + " EN EL FOSO AL " + F(Math.Round(inBay.Progress * 100)) + " % · " + tr.Waiting + " EN COLA"
                            : "SIN VEHÍCULO EN EL FOSO";
                        var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                        saves.Save(twin, SaveReason.Manual);
                        // El terreno no es estado de partida: se reaplica al construir la gemela, antes de restaurar.
                        LoadOutcome load = saves.Load(cfg =>
                        {
                            GameManager fresh = Program.CreateGameUnstarted(cfg);
                            fresh.Context.Modifiers.SetSource("scenario.terrain", terrain);
                            return fresh;
                        }, twin.Config);
                        RepairState restored = load.Game != null ? load.Game.Context.Services.Get<RepairState>() : null;
                        reloadMatches = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0 && load.Game.ComputeStateHash() == twin.ComputeStateHash()
                            && inBay != null && restored != null && restored.Jobs.Count == tr.Jobs.Count
                            && Math.Abs(restored.Of(inBay.Serial).Elapsed - inBay.Elapsed) < 1e-9;
                        twin.Dispose();
                        twin = load.Game;
                        workshop[twin] = true;
                    }
                }
            }

            RepairState ra = shop.Context.Services.Get<RepairState>();
            RepairState rp = plain.Context.Services.Get<RepairState>();
            FleetSnapshot fp = FleetSnapshot.Of(plain);
            FleetSnapshot fa = FleetSnapshot.Of(shop);
            OrderSummary sp = Summarize(plain);
            OrderSummary sa = Summarize(shop);
            double kgPlain = plain.Context.Counters.Get(LogisticsCounters.DeliveredKg);
            double kgShop = shop.Context.Counters.Get(LogisticsCounters.DeliveredKg);
            double brPlain = plain.Context.Counters.Get(LogisticsCounters.ConvoyBreakdowns);
            double brShop = shop.Context.Counters.Get(LogisticsCounters.ConvoyBreakdowns);
            double kmPlain = plain.Context.Counters.Get(LogisticsCounters.ConvoyKm);
            double kmShop = shop.Context.Counters.Get(LogisticsCounters.ConvoyKm);
            Line("SIN TALLER: " + fp.Text + " · CHASIS MEDIO EN CAMPAÑA " + FleetSystem.Percent(wear[plain].Average) + " · " + wear[plain].DownHours + " H-UNIDAD FUERA DE SERVICIO");
            Line("CON TALLER: " + fa.Text + " · CHASIS MEDIO EN CAMPAÑA " + FleetSystem.Percent(wear[shop].Average) + " · " + wear[shop].DownHours + " H-UNIDAD FUERA DE SERVICIO");
            Line("AVERÍAS EN RUTA: SIN TALLER " + F(brPlain) + " EN " + F(Math.Round(kmPlain)) + " KM-VEHÍCULO (" + F(Math.Round(brPlain * 1000 / Math.Max(1, kmPlain), 2))
                + "/1000 KM) · CON TALLER " + F(brShop) + " EN " + F(Math.Round(kmShop)) + " KM-VEHÍCULO (" + F(Math.Round(brShop * 1000 / Math.Max(1, kmShop), 2)) + "/1000 KM)");
            Line("ENTREGADO: SIN TALLER " + F(Math.Round(kgPlain / 1000, 1)) + " T · CON TALLER " + F(Math.Round(kgShop / 1000, 1)) + " T");
            Line("SOSTENIMIENTO SIN TALLER: " + sp.Text);
            Line("SOSTENIMIENTO CON TALLER: " + sa.Text);
            Line("RIESGO MEDIO DE AVERÍA POR 100 KM DE CARRETERA EN CAMPAÑA: SIN TALLER " + F(Math.Round(wear[plain].Risk * 100, 2)) + " % · CON TALLER "
                + F(Math.Round(wear[shop].Risk * 100, 2)) + " % · AL CIERRE: SIN TALLER " + F(Math.Round(fp.Risk * 100, 2)) + " % · CON TALLER " + F(Math.Round(fa.Risk * 100, 2)) + " %");
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);
            var model = new RepairModel();
            model.Refresh(shop);
            Line(model.StatusText);
            Line(model.PolicyText + " · " + model.ServicesText + " · " + model.BaysText);
            foreach (RepairJobRow row in model.Jobs) Line("  " + row.Title + ": " + row.WorkText + " · " + row.StateText);
            foreach (RepairUnitRow row in model.Units.Take(4)) Line("  " + row.Title + ": " + row.WearText);
            Line(model.SummaryText);
            Line(RepairModel.DashboardText(shop));
            Line(RepairModel.DashboardText(plain));
            foreach (string fragment in new[] { "ENTRA EN EL TALLER (AUTOMÁTICO", "SALE DEL TALLER", "PARTE DEL TALLER DEL PARQUE" })
            {
                Line(shop.Log.FindLatestContaining(fragment).Message ?? "SIN MENSAJE: " + fragment);
            }

            report.Check("TALLER: la política automática repara y revisa el parque en flujo real; sin política no entra ninguna unidad",
                ra.TotalRepairs >= 3 && ra.TotalServices >= 1 && ra.Jobs.All(j => j.Auto) && ra.AutoJobs == ra.TotalJobs + ra.Jobs.Count
                && ra.TotalRestored > 0.5 && ra.Spent(shop.Context.Services.Get<GameCatalog>().Items.Require(ItemKeys.SpareParts)) > 0
                && Math.Abs(shop.Context.Counters.Get(LogisticsCounters.RepairRestored) - ra.TotalRestored) < 1e-6
                && shop.Context.Counters.Get(LogisticsCounters.RepairJobs) == ra.TotalJobs
                && rp.TotalJobs == 0 && rp.Jobs.Count == 0 && rp.AutoJobs == 0);
            report.Check("DESGASTE: sin taller el parque cierra con peor chasis, más unidades fuera de revisión y más horas fuera de servicio",
                fp.Average < fa.Average - 0.1 && fp.Overdue > fa.Overdue && wear[plain].DownHours > wear[shop].DownHours && wear[plain].Average < wear[shop].Average);
            // 0.0.91: el contraste se mide al cierre, con el desgaste ya acumulado; la media de campaña incluye los primeros
            // días, con los dos parques aún nuevos, y depende de cuántos kilómetros pida el frente.
            report.Check("DESGASTE: el chasis desgastado y fuera de revisión eleva el riesgo de avería del parque (mayor en campaña y más de 1.2 veces al cierre sin taller)",
                wear[plain].Risk > wear[shop].Risk && fp.Risk > fa.Risk * 1.2);
            // Las entregas siguen a la demanda de los puestos, que desde 0.0.50 depende también de la fatiga de cada
            // guarnición: el sostenimiento se mide por la demanda desatendida y las entregas solo como margen.
            report.Check("TALLER: el sostenimiento no se resiente por los vehículos en el foso (demanda desatendida no peor; entregas al menos el 95 %)",
                kgShop >= kgPlain * 0.95 && sa.Unmet <= sp.Unmet * 1.05 + 1);
            report.Check("TALLER: panel con política, fosos, trabajos y unidades; tablero con el chasis medio y la marca de automático",
                model.Visible && model.Policy == RepairPolicy.Below60 && model.Services && model.Units.Count + model.Jobs.Count == shop.Context.Services.Get<FleetState>().Units.Count
                && RepairModel.DashboardText(shop).EndsWith(" · AUTOMÁTICO", StringComparison.Ordinal) && RepairModel.DashboardText(plain).Contains("CHASIS MEDIO"));
            report.Check("TALLER: gemela guardada con un vehículo en el foso, idéntica hasta el final",
                reloadMatches && shop.ComputeStateHash() == twin.ComputeStateHash());

            long measured = tps * 600L;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            twin.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON TALLER AUTOMÁTICO Y 12 ÓRDENES PERMANENTES: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO");
            report.Check("TALLER: coste estable (< 60 µs y < 96 B por ciclo)", usPerTick < 60 && bytesPerTick < 96);
            plain.Dispose();
            shop.Dispose();
            twin.Dispose();
        }

        /// <summary>Muestreo horario del chasis medio y de las unidades fuera de servicio fuera del taller.</summary>
        private sealed class WearTrack
        {
            private double _sum;
            private double _risk;
            private int _samples;
            private int _riskSamples;

            public int DownHours { get; private set; }

            public double Average => _samples > 0 ? _sum / _samples : 1;

            /// <summary>Probabilidad media de avería por 100 km de carretera de las unidades del parque fuera del taller.</summary>
            public double Risk => _riskSamples > 0 ? _risk / _riskSamples : 0;

            public void Sample(GameManager g)
            {
                FleetState fleet = g.Context.Services.Get<FleetState>();
                if (fleet.Units.Count == 0) return;
                double sum = 0;
                foreach (FleetUnit u in fleet.Units)
                {
                    sum += u.Condition;
                    if (u.Status == FleetUnitStatus.Workshop) continue;
                    if (u.Unserviceable) DownHours++;
                    _risk += ConvoyHazards.BreakdownChance(u.Condition, RoadClass.Road, 100, 1, u.BreakdownFactor);
                    _riskSamples++;
                }

                _sum += sum / fleet.Units.Count;
                _samples++;
            }
        }

        /// <summary>Estado del parque al cierre.</summary>
        private sealed class FleetSnapshot
        {
            public double Average;
            public double Worst;
            public int Overdue;
            public int Down;

            /// <summary>Probabilidad media de avería por 100 km de carretera del parque al cierre (0.0.91).</summary>
            public double Risk;
            public string Text = string.Empty;

            public static FleetSnapshot Of(GameManager g)
            {
                FleetState fleet = g.Context.Services.Get<FleetState>();
                var s = new FleetSnapshot { Worst = 1 };
                string worst = string.Empty;
                double km = 0;
                foreach (FleetUnit u in fleet.Units)
                {
                    s.Average += u.Condition;
                    s.Risk += ConvoyHazards.BreakdownChance(u.Condition, RoadClass.Road, 100, 1, u.BreakdownFactor);
                    km += u.Odometer;
                    if (u.ServiceOverdue) s.Overdue++;
                    if (u.Unserviceable) s.Down++;
                    if (u.Condition < s.Worst)
                    {
                        s.Worst = u.Condition;
                        worst = u.Callsign;
                    }
                }

                s.Average /= Math.Max(1, fleet.Units.Count);
                s.Risk /= Math.Max(1, fleet.Units.Count);
                s.Text = fleet.Units.Count + " UNIDADES · " + F(Math.Round(km)) + " KM · CHASIS MEDIO AL CIERRE " + FleetSystem.Percent(s.Average) + " · PEOR "
                    + worst + " " + FleetSystem.Percent(s.Worst) + " · " + s.Overdue + " FUERA DE REVISIÓN · " + s.Down + " FUERA DE SERVICIO";
                return s;
            }
        }

        /// <summary>
        /// Minuto 1: centro de rutas, línea de gasóleo, órdenes permanentes y material del Alto Mando.
        /// Minuto 2: una cisterna y un camión. Minuto 3: palés y gasóleo de Base Central a cada puesto
        /// y, con taller, la política automática. Cada 3 h, el Alto Mando repone palés, repuestos,
        /// chatarra, rodamientos, filtros y gasóleo.
        /// </summary>
        private static void RepairActionsOf(GameManager g, int minute, bool workshop)
        {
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
                foreach ((string key, double amount) in new[]
                {
                    (ItemKeys.Scrap, 4000.0), (ItemKeys.SpareParts, 300.0), (ItemKeys.Fuel, 6000.0), ("cmp.bearing", 60.0), ("cmp.filter", 60.0),
                })
                {
                    ItemId item = catalog.Items.Require(key);
                    if (stock.Capacity(item) < amount) stock.SetCapacity(item, amount);
                    stock.SetAmount(item, amount);
                }

                return;
            }

            if (minute == 2)
            {
                g.Enqueue(new OrderVehicleCommand("veh.tanker"));
                g.Enqueue(new OrderVehicleCommand("veh.truck6x6"));
                return;
            }

            if (minute == 3)
            {
                foreach (SectorDefinition sector in catalog.Sectors)
                {
                    g.Enqueue(new CreateRouteOrderCommand(string.Empty, sector.Id, ConvoyKind.Pallets));
                    g.Enqueue(new CreateRouteOrderCommand(string.Empty, sector.Id, ConvoyKind.Fuel));
                }

                if (workshop) g.Enqueue(new SetRepairPolicyCommand(RepairPolicy.Below60, true));
                return;
            }

            if (minute % 180 == 4)
            {
                string[] keys =
                {
                    ItemKeys.Pallet762, ItemKeys.Pallet9, ItemKeys.Pallet556, ItemKeys.Pallet127, ItemKeys.PalletAT, ItemKeys.PalletMortar,
                    ItemKeys.SpareParts, ItemKeys.Scrap, "cmp.bearing", "cmp.filter",
                };
                foreach (string key in keys)
                {
                    ItemId item = catalog.Items.Require(key);
                    stock.SetAmount(item, stock.Capacity(item));
                }

                stock.SetAmount(fleet.FuelItem, stock.Capacity(fleet.FuelItem));
            }
        }
    }
}
