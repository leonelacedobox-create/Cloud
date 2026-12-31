using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Air;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int AirDays = 7;
        private const int AirIsolateMinute = 2 * 1440;
        private static readonly string[] AirCutRoutes =
        {
            "rt.bridge", "rt.canal", "rt.riverside", "rt.industrial", "rt.ring", "rt.containment", "rt.south_ring",
        };

        private static readonly string[] AirIsolated = { "sec.north_bridge", "sec.industrial_zone" };

        /// <summary>
        /// 0.0.34: puente aéreo en flujo real con las amenazas de catálogo. Tres campañas con la misma
        /// semilla: autorización del puente aéreo y encargo de un helicóptero de carga en el minuto 2
        /// (72 h de montaje en la nave), reabastecimiento del Alto Mando en Base Central cada 3 h, y
        /// a las 48 h el mando cierra las siete rutas que llegan a PUENTE NORTE (PN, zona de toma
        /// improvisada) y a ZONA INDUSTRIAL (ZI, sin zona de toma): sin convoyes posibles. La columna SIN
        /// PUENTE no ordena vuelos; las columnas de PUENTE AÉREO fijan la política automática de
        /// puestos aislados. Comprueba el alta y el repostaje del helicóptero, los aterrizajes en PN, la
        /// autorización del lanzamiento tras tres vuelos y los lanzamientos en ZI con equipos y
        /// dispersión, la menor demanda desatendida de los puestos aislados frente a la columna sin
        /// puente, el panel y el tablero, la gemela guardada con un vuelo en el aire y el coste.
        /// </summary>
        private static void Airlift(Report report, ulong seed)
        {
            GameManager plain = Program.CreateGame(seed);
            plain.Start();
            GameManager air = Program.CreateGame(seed);
            air.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            int tps = air.Config.TicksPerSecond;
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;
            int heloMinute = -1, firstSortieMinute = -1, dropMinute = -1, maxInFlight = 0, minRigs = AirliftState.MaxRigs;
            var phases = new HashSet<AirPhase>();

            for (int minute = 1; minute <= AirDays * 1440; minute++)
            {
                AirActionsOf(plain, minute, false);
                AirActionsOf(air, minute, true);
                AirActionsOf(twin, minute, true);
                plain.Step(tps);
                air.Step(tps);
                twin.Step(tps);

                AirliftState state = air.Context.Services.Get<AirliftState>();
                FleetState fleet = air.Context.Services.Get<FleetState>();
                if (heloMinute < 0 && fleet.Units.Any(u => u.Definition.Airborne)) heloMinute = minute;
                if (firstSortieMinute < 0 && state.TotalSorties > 0) firstSortieMinute = minute;
                if (dropMinute < 0 && state.Sorties.Any(s => s.Mode == AirMode.Drop)) dropMinute = minute;
                maxInFlight = Math.Max(maxInFlight, state.Sorties.Count);
                if (state.RigsIssued) minRigs = Math.Min(minRigs, state.Rigs);
                foreach (AirSortie s in state.Sorties) phases.Add(s.Phase);

                if (!reloaded && dropMinute > 0 && minute > dropMinute)
                {
                    AirliftState twinAir = twin.Context.Services.Get<AirliftState>();
                    AirSortie flying = twinAir.Sorties.FirstOrDefault(s => s.Phase == AirPhase.Outbound || s.Phase == AirPhase.OverTarget);
                    if (flying != null || minute >= (AirDays - 1) * 1440)
                    {
                        reloaded = true;
                        reloadMinute = minute;
                        reloadState = flying != null
                            ? flying.Label + " (" + AirliftResults.ModeLabel(flying.Mode) + " EN " + flying.Sector.Callsign + ", " + AirliftResults.PhaseLabel(flying.Phase) + ")"
                            : "SIN VUELO EN EL AIRE";
                        var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                        saves.Save(twin, SaveReason.Manual);
                        LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                        AirliftState restored = load.Game != null ? load.Game.Context.Services.Get<AirliftState>() : null;
                        reloadMatches = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0 && load.Game.ComputeStateHash() == twin.ComputeStateHash()
                            && flying != null && restored != null && restored.Sorties.Count == twinAir.Sorties.Count
                            && restored.Find(flying.Number) != null && restored.Find(flying.Number).Phase == flying.Phase;
                        twin.Dispose();
                        twin = load.Game;
                    }
                }
            }

            AirliftState a = air.Context.Services.Get<AirliftState>();
            AirSummary sp = AirSummarize(plain);
            AirSummary sa = AirSummarize(air);
            int landings = CountLog(air, " ATERRIZA EN PUENTE NORTE (PN)");
            int drops = CountLog(air, " LANZA SOBRE ZONA INDUSTRIAL (ZI)");
            bool dropUnlocked = air.Context.Services.Get<UnlockState>().IsUnlocked(AirliftState.DropUnlock);
            Line("HELICÓPTERO DE CARGA EN EL PARQUE EN EL MIN " + heloMinute + " · PRIMER VUELO EN EL MIN " + firstSortieMinute + " · PRIMER LANZAMIENTO EN EL MIN " + dropMinute);
            Line("SIN PUENTE AÉREO: " + sp.Text);
            Line("PUENTE AÉREO: " + sa.Text);
            Line("VUELOS " + a.TotalSorties + " (" + a.AutoSorties + " AUTOMÁTICOS) · " + landings + " ATERRIZAJES EN PN · " + drops + " LANZAMIENTOS EN ZI · "
                + FleetSystem.Tonnes(a.TotalKg) + " ENTREGADAS · " + FleetSystem.L(a.TotalFuel) + " L CONSUMIDOS · " + ConvoySystemKm(a.TotalKm) + " KM");
            Line("LANZAMIENTO: " + a.TotalDropped + " POSICIONES LANZADAS, " + a.TotalScattered + " DISPERSAS · EQUIPOS MÍNIMOS " + minRigs + "/" + AirliftState.MaxRigs
                + " · FUEGO ANTIAÉREO: " + a.TotalHits + " IMPACTOS, " + a.TotalAborted + " ABORTADOS, " + a.TotalLost + " DERRIBADOS");
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);
            var model = new AirliftModel();
            model.Refresh(air);
            Line(model.StatusText);
            Line(model.PolicyText + " · " + model.RigsText);
            foreach (AircraftRow row in model.Aircraft) Line("  " + row.Callsign + ": " + row.StateText + " · " + row.DetailText);
            foreach (AirTargetRow row in model.Targets) Line("  " + row.Name + ": " + row.AutonomyText + " · " + row.GroundText + " · " + row.ThreatText);
            Line(model.SummaryText);
            Line(AirliftModel.DashboardText(air));
            foreach (string fragment in new[] { "EN PREPARACIÓN PARA", "ATERRIZA EN", "LANZA SOBRE", "DE REGRESO EN BASE CENTRAL", "EL ALTO MANDO ENTREGA 24 EQUIPOS", "PARTE DEL PUENTE AÉREO" })
            {
                Line(air.Log.FindLatestContaining(fragment).Message ?? "SIN MENSAJE: " + fragment);
            }

            FleetState fa = air.Context.Services.Get<FleetState>();
            report.Check("PUENTE AÉREO: alta del helicóptero de carga tras 72 h de montaje y repostaje en flujo real",
                heloMinute > 72 * 60 && heloMinute < 80 * 60 && firstSortieMinute > heloMinute && fa.Units.Count(u => u.Definition.Airborne) + a.TotalLost == 1);
            report.Check("PUENTE AÉREO: vuelos automáticos a los puestos aislados por tierra, con carga, vuelo y regreso",
                // 0.0.87: con la asignación de rutina recalibrada al fuego medido, los puestos aislados piden menos carga por día.
                a.AutoSorties == a.TotalSorties && a.TotalSorties >= 6 && landings >= 3 && a.TotalKg > 3500
                && phases.Contains(AirPhase.Loading) && phases.Contains(AirPhase.Outbound) && phases.Contains(AirPhase.OverTarget) && phases.Contains(AirPhase.Return)
                && Math.Abs(air.Context.Counters.Get(LogisticsCounters.AirSorties) - a.TotalSorties) < 1e-9);
            report.Check("LANZAMIENTO: autorizado tras tres vuelos; ZI, sin zona de toma, recibe lanzamientos con equipos y dispersión",
                dropUnlocked && a.RigsIssued && drops >= 3 && a.TotalDropped > 0 && a.TotalScattered < a.TotalDropped && minRigs < AirliftState.MaxRigs
                && dropMinute > firstSortieMinute);
            report.Check("PUENTE AÉREO: los puestos aislados sostenidos por aire acumulan menos demanda desatendida que sin puente",
                sa.Unmet < sp.Unmet * 0.6 && sp.Unmet > 0 && sa.EndAutonomy > sp.EndAutonomy);
            report.Check("PUENTE AÉREO: panel con helicóptero, seis puestos y política; tablero con los puestos aislados",
                model.Visible && model.Aircraft.Count == fa.Units.Count(u => u.Definition.Airborne) && model.Targets.Count == 6
                && model.Targets.Count(t => t.Isolated) == 2 && AirliftModel.DashboardText(air).Contains("AISLADOS: PN, ZI")
                && AirliftModel.DashboardText(air).EndsWith(" · AUTOMÁTICO"));
            report.Check("PUENTE AÉREO: gemela guardada con un vuelo en el aire, idéntica hasta el final",
                reloadMatches && air.ComputeStateHash() == twin.ComputeStateHash());

            long measured = tps * 600L;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            twin.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON PUENTE AÉREO AUTOMÁTICO Y DOS PUESTOS AISLADOS: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO");
            report.Check("PUENTE AÉREO: coste estable (< 60 µs y < 96 B por ciclo)", usPerTick < 60 && bytesPerTick < 96);
            plain.Dispose();
            air.Dispose();
            twin.Dispose();
        }

        private static string ConvoySystemKm(double km) => Retaguardia.Logistics.Convoys.ConvoySystem.Km(km);

        private static int CountLog(GameManager g, string fragment)
        {
            int n = 0;
            for (int i = 0; i < g.Log.Count; i++)
            {
                if (g.Log[i].Message.Contains(fragment)) n++;
            }

            return n;
        }

        /// <summary>Balance de los dos puestos aislados de una columna.</summary>
        private sealed class AirSummary
        {
            public double Unmet;
            public double EndAutonomy;
            public string Text = string.Empty;
        }

        private static AirSummary AirSummarize(GameManager g)
        {
            OutpostState outposts = g.Context.Services.Get<OutpostState>();
            GameCatalog catalog = outposts.Catalog;
            double factor = OutpostSystem.Factor(g.Context);
            var s = new AirSummary { EndAutonomy = double.PositiveInfinity };
            var parts = new List<string>();
            foreach (string id in AirIsolated)
            {
                Outpost o = outposts.Of(catalog.Sectors.Require(id));
                double unmet = 0;
                foreach (OutpostUpkeepLine line in o.Lines) unmet += line.Unmet;
                s.Unmet += unmet;
                double days = o.Autonomy(factor);
                s.EndAutonomy = Math.Min(s.EndAutonomy, days);
                OutpostUpkeepLine critical = o.Critical(factor);
                parts.Add(o.Callsign + " DESATENDIDO " + F(unmet) + ", AUTONOMÍA AL CIERRE " + OutpostSystem.Days(days)
                    + (critical != null ? " (" + catalog.Items[critical.Item].Name + " " + F(o.Stock.Get(critical.Item)) + ", BASE " + F(g.Context.Services.Get<EconomyState>().Base.Get(critical.Item)) + ")" : string.Empty));
            }

            s.Text = string.Join(" · ", parts);
            return s;
        }

        /// <summary>
        /// Minuto 1: centro de rutas y autorización del puente aéreo. Minuto 2: material del Alto Mando y
        /// encargo del helicóptero; en las columnas de puente aéreo, política de puestos aislados. Cada
        /// 3 h, el Alto Mando repone palés, repuestos y gasóleo en Base Central. A las 48 h, el mando
        /// cierra las rutas de PN y ZI.
        /// </summary>
        private static void AirActionsOf(GameManager g, int minute, bool bridge)
        {
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            GameCatalog catalog = g.Context.Services.Get<GameCatalog>();
            FleetState fleet = g.Context.Services.Get<FleetState>();
            Stockpile stock = eco.Base;
            if (minute == 1)
            {
                UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently(AirliftState.Unlock);
                return;
            }

            if (minute == 2)
            {
                foreach ((string key, double amount) in new[] { (ItemKeys.Scrap, 6000.0), (ItemKeys.SpareParts, 450.0), (ItemKeys.Fuel, 6000.0) })
                {
                    ItemId item = catalog.Items.Require(key);
                    if (stock.Capacity(item) < amount) stock.SetCapacity(item, amount);
                    stock.SetAmount(item, amount);
                }

                g.Enqueue(new OrderVehicleCommand("veh.helo"));
                if (bridge) g.Enqueue(new SetAirPolicyCommand(AirPolicy.Isolated));
                return;
            }

            if (minute == AirIsolateMinute)
            {
                foreach (string route in AirCutRoutes) g.Enqueue(new SetRouteClosedCommand(route, true));
            }

            if (minute % 180 == 4)
            {
                string[] pallets = { ItemKeys.Pallet762, ItemKeys.Pallet9, ItemKeys.Pallet556, ItemKeys.Pallet127, ItemKeys.PalletAT, ItemKeys.PalletMortar };
                foreach (string key in pallets)
                {
                    ItemId plt = catalog.Items.Require(key);
                    stock.SetAmount(plt, stock.Capacity(plt));
                }

                ItemId parts = catalog.Items.Require(ItemKeys.SpareParts);
                stock.SetAmount(parts, stock.Capacity(parts));
                stock.SetAmount(fleet.FuelItem, stock.Capacity(fleet.FuelItem));
            }
        }
    }
}
