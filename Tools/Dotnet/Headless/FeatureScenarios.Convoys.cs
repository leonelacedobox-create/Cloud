using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int ConvoyDays = 7;

        private const int ConvoyReloadDay = 5;

        private const int ConvoyTankerDay = 3;

        /// <summary>
        /// 0.0.28: despacho de convoyes en flujo real. Siete días de campaña con el operador de la
        /// fase 2 y el muelle autorizado en el minuto 30: las cajas cerradas salen del polvorín en
        /// palés y el centro de convoyes despacha cada 30 min un convoy rápido de palés al puesto de
        /// turno con 2 o más palés en el muelle; desde el día 3 una cisterna dada de alta lleva
        /// gasóleo de la refinería (sustituida) cada 2 h; un corte de vía forzado detiene un convoy en
        /// marcha hasta el despeje; una gemela se guarda el día 5 con un convoy en ruta. Comprueba la
        /// conservación de los palés, consumo físico, entrega despaletizada, regreso de palés vacíos,
        /// coherencia de contadores y depósitos, rechazos y coste.
        /// </summary>
        private static void Convoys(Report report, ulong seed)
        {
            GameManager game = Program.NoUpkeep(Program.CreateGame(seed));
            game.Start();
            GameManager twin = Program.NoUpkeep(Program.CreateGame(seed));
            twin.Start();
            var ops = new Dictionary<GameManager, ConvoyOps>
            {
                [game] = new ConvoyOps(),
                [twin] = new ConvoyOps(),
            };
            int tps = game.Config.TicksPerSecond;
            ConvoyState probeState = game.Context.Services.Get<ConvoyState>();
            EconomyState probeEco = game.Context.Services.Get<EconomyState>();
            int depots = probeState.Catalog.Sectors.Count(s => probeEco.TryGetLocation(ConvoyState.LocationOf(s), out _));
            bool idleBeforeRoutes = true, reloadMatches = false, reloaded = false;
            int reloadMinute = -1, openMinute = -1, reloadInTransit = 0, maxActive = 0, haltedMinutes = 0;
            var tracked = new Dictionary<int, (Convoy Convoy, double Rates)>();
            int checkedConvoys = 0, fuelViolations = 0;
            double minRatio = double.MaxValue, maxRatio = 0;

            for (int minute = 1; minute <= ConvoyDays * 1440; minute++)
            {
                foreach (GameManager g in new[] { game, twin })
                {
                    ConvoyOps o = ops[g];
                    o.Industry.Decide(g);
                    ConvoyActions(g, minute, o);
                }

                game.Step(tps);
                twin.Step(tps);
                ConvoyState state = game.Context.Services.Get<ConvoyState>();
                FleetState fleet = game.Context.Services.Get<FleetState>();
                if (openMinute < 0)
                {
                    if (ConvoySystem.IsUnlocked(game.Context, fleet)) openMinute = minute;
                    else idleBeforeRoutes &= state.Convoys.Count == 0 && state.Minute == 0;
                }

                maxActive = Math.Max(maxActive, state.Convoys.Count);
                if (state.HaltedCount > 0) haltedMinutes++;

                // Consumo físico de cada convoy cerrado: entre el de las unidades en vacío y a plena carga.
                foreach (Convoy c in state.Convoys)
                {
                    if (tracked.ContainsKey(c.Number)) continue;
                    double rates = 0;
                    foreach (int serial in c.Serials) rates += fleet.Unit(serial).Definition.FuelPer100Km / 100;
                    tracked[c.Number] = (c, rates);
                }

                foreach (int number in tracked.Keys.ToList())
                {
                    if (state.Find(number) != null) continue;
                    var t = tracked[number];
                    tracked.Remove(number);
                    checkedConvoys++;
                    double factor = game.Context.Modifiers.Factor(StatKeys.LogisticsFuelUse);
                    double full = t.Convoy.Km * t.Rates * factor;
                    double ratio = full > 0 ? t.Convoy.Fuel / full : 0;
                    minRatio = Math.Min(minRatio, ratio);
                    maxRatio = Math.Max(maxRatio, ratio);
                    if (!t.Convoy.Towing && (ratio < ConvoyState.EmptyFuelFactor - 1e-6 || ratio > 1 + 1e-6)) fuelViolations++;
                }

                ConvoyState twinState = twin.Context.Services.Get<ConvoyState>();
                bool inTransit = twinState.Convoys.Any(c => c.Leg != null && c.LegKm > 0.5);
                if (!reloaded && minute >= ConvoyReloadDay * 1440 && (inTransit || minute >= (ConvoyDays - 1) * 1440))
                {
                    reloaded = true;
                    reloadMinute = minute;
                    reloadInTransit = twinState.Convoys.Count(c => c.Moving);
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.NoUpkeep(Program.CreateGameUnstarted(cfg)), twin.Config);
                    reloadMatches = load.Status == LoadStatus.Loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash() && load.Warnings.Count == 0;
                    ConvoyOps o = ops[twin];
                    ops.Remove(twin);
                    twin.Dispose();
                    twin = load.Game;
                    ops[twin] = o;
                }
            }

            ConvoyState final = game.Context.Services.Get<ConvoyState>();
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            FleetState finalFleet = game.Context.Services.Get<FleetState>();
            DockState dock = game.Context.Services.Get<DockState>();
            ConvoyOps main = ops[game];
            double depotBoxes = 0, depotFuel = 0;
            int suppliedSectors = 0;
            foreach (SectorDefinition s in final.Catalog.Sectors)
            {
                Stockpile depot = final.Depot(s);
                double boxes = dock.Rules.Sum(r => depot.Get(r.Box));
                depotBoxes += boxes;
                depotFuel += depot.Get(finalFleet.FuelItem);
                if (boxes > 0) suppliedSectors++;
            }

            Line("DEPÓSITOS DE PUESTO REGISTRADOS: " + depots + " · CENTRO DE CONVOYES EN SERVICIO EN EL MIN " + openMinute);
            Line("CAJAS CERRADAS " + F(game.Context.Counters.Get(ProductionCounters.Boxes)) + " · PALÉS MONTADOS " + F(game.Context.Counters.Get(LogisticsCounters.Pallets))
                + " · ÓRDENES RÁPIDAS " + main.Attempts + " (" + main.Done + " CURSADAS, " + main.Refused + " RECHAZADAS: " + string.Join(", ", main.Reasons.Select(kv => kv.Key + " " + kv.Value)) + ")");
            Line("CONVOYES: " + final.TotalDispatched + " DESPACHADOS · " + final.TotalCompleted + " DE REGRESO · MÁXIMO " + maxActive + " A LA VEZ · "
                + haltedMinutes + " MIN CON ALGÚN CONVOY DETENIDO");
            Line("ENTREGADO: " + F(final.TotalBoxes) + " CAJAS DE " + F(final.TotalPallets) + " PALÉS EN " + suppliedSectors + " PUESTOS · " + F(final.TotalLiters)
                + " L EN CISTERNA (" + main.FuelDone + " CISTERNAS) · " + F(final.TotalKm) + " KM · " + F(final.TotalFuel) + " L QUEMADOS EN RUTA");
            Line("CONSUMO POR CONVOY RESPECTO A PLENA CARGA: " + F(minRatio) + "–" + F(maxRatio) + " EN " + checkedConvoys + " CONVOYES CERRADOS");
            Line("CORTE FORZADO: " + main.BlockText);
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + " CON " + reloadInTransit + " CONVOYES EN RUTA · CISTERNAS EN EL PARQUE: "
                + finalFleet.Units.Count(u => u.Definition.Cargo == CargoRestriction.LiquidOnly) + " · UNIDADES " + string.Join(", ", finalFleet.Units.Select(u => u.Callsign + " " + F(u.Odometer) + " KM")));
            var model = new ConvoyModel();
            model.Refresh(game);
            Line(model.StatusText);
            Line(model.LoadText);
            Line(model.StockText);
            Line(model.FuelText);
            foreach (ConvoySectorRow row in model.Sectors)
            {
                Line("  " + row.Name + ": " + row.RouteText + " · " + row.DepotText + (row.CanPallets ? string.Empty : " · " + row.PalletBlock));
            }

            foreach (ConvoyRow row in model.Convoys) Line("  " + row.Title + ": " + row.PhaseText + " · " + row.LoadText);
            Line(model.SummaryText);
            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(game);
            Line(dashboard.ConvoyText);
            foreach (string fragment in new[] { "EN FORMACIÓN PARA", "SALE DE BASE CENTRAL", "DESCARGA EN PUESTO AVANZADO", "DE REGRESO EN BASE CENTRAL", "DETENIDO EN", "REANUDA LA MARCHA" })
            {
                Line(game.Log.FindLatestContaining(fragment).Message ?? "SIN MENSAJE: " + fragment);
            }

            report.Check("CONVOYES: depósito por puesto avanzado; centro inactivo hasta el centro de rutas y la dotación del parque",
                depots == final.Catalog.Sectors.Count && idleBeforeRoutes && openMinute > 0);
            // Conservación de palés: montados = entregados + en muelle + en convoyes (ida o regreso cargados).
            double built = game.Context.Counters.Get(LogisticsCounters.Pallets);
            double onDock = dock.Rules.Sum(r => eco.Base.Get(r.Pallet));
            double onRoad = 0;
            foreach (Convoy c in final.Convoys)
            {
                List<ConvoyLoad> loads = c.Phase == ConvoyPhase.Return ? c.Backload : c.Cargo;
                onRoad += loads.Where(l => dock.RuleForPallet(l.Item) != null).Sum(l => l.Amount);
            }

            // Desde 0.0.30 las emboscadas sin escolta pueden destruir parte de la carga.
            double lostPallets = final.Lost.Where(l => dock.RuleForPallet(l.Item) != null).Sum(l => l.Amount);
            int palletConvoys = main.Done - main.FuelDone;
            Line("PALÉS: " + F(built) + " MONTADOS = " + F(final.TotalPallets) + " ENTREGADOS + " + F(onDock) + " EN MUELLE + " + F(onRoad) + " EN RUTA + "
                + F(lostPallets) + " PERDIDOS EN EMBOSCADAS · "
                + palletConvoys + " CONVOYES DE PALÉS · " + main.FuelDone + " CISTERNAS");
            report.Check("CONVOYES: cadena real fábrica → paletizado → convoy → puesto; cada palé montado está entregado, en muelle, en ruta o perdido en emboscada",
                palletConvoys >= 3 && final.TotalPallets >= 3 && suppliedSectors >= 2 && Math.Abs(built - final.TotalPallets - onDock - onRoad - lostPallets) < 1e-6
                && Math.Abs(final.TotalBoxes - dock.Rules.First().BoxesPerPallet * final.TotalPallets) < 1e-6 && final.TotalDispatched >= 20);
            report.Check("CONVOYES: depósitos y contadores coherentes con lo entregado; palés vacíos de regreso",
                Math.Abs(depotBoxes - final.TotalBoxes) < 1e-6 && Math.Abs(depotFuel - final.TotalLiters) < 1e-6
                && Math.Abs(game.Context.Counters.Get(LogisticsCounters.DeliveredBoxes) - final.TotalBoxes) < 1e-6
                && Math.Abs(game.Context.Counters.Get(LogisticsCounters.ConvoyFuel) - final.TotalFuel) < 1e-6
                && game.Context.Counters.Get(LogisticsCounters.ConvoysCompleted) == final.TotalCompleted
                && main.FramesBack > 0);
            report.Check("CONVOYES: consumo de cada convoy entre el de vacío (70 %) y el de plena carga",
                checkedConvoys >= 10 && fuelViolations == 0 && maxRatio < 1 && minRatio >= ConvoyState.EmptyFuelFactor - 1e-6);
            report.Check("CONVOYES: cisterna de gasóleo entregada sin bajar de la reserva del parque",
                main.FuelDone >= 1 && final.TotalLiters > 0 && main.ReserveKept);
            report.Check("CONVOYES: corte de vía forzado detiene el convoy y reanuda tras el despeje", main.BlockResolved);
            report.Check("CONVOYES: panel con 6 puestos y convoyes en marcha; tablero con su línea",
                model.Visible && model.Sectors.Count == final.Catalog.Sectors.Count && model.Convoys.Count == final.Convoys.Count
                && dashboard.ConvoyText.StartsWith("CONVOYES: ", StringComparison.Ordinal));
            report.Check("CONVOYES: gemela guardada el día 5 con un convoy en ruta, idéntica hasta el final",
                reloadMatches && reloadInTransit > 0 && game.ComputeStateHash() == twin.ComputeStateHash());

            string refusals = ConvoyRefusals(game, out bool refusalsOk);
            Line(refusals);
            report.Check("CONVOYES: rechaza destino inexistente, carga vacía o no admitida, falta de existencias y unidades no listas", refusalsOk);

            long measured = tps * 600L;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            twin.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON CONVOYES EN MARCHA: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO");
            report.Check("CONVOYES: coste estable (< 60 µs y < 96 B por ciclo)", usPerTick < 60 && bytesPerTick < 96);
            game.Dispose();
            twin.Dispose();
        }

        /// <summary>Mando logístico de una partida, igual en la gemela.</summary>
        private sealed class ConvoyOps
        {
            public readonly IndustryOperator Industry = Phase2Operator(true);

            public readonly SortedDictionary<string, int> Reasons = new SortedDictionary<string, int>(StringComparer.Ordinal);
            public QuickConvoyCommand Pending;
            public int Turn;
            public int Attempts;
            public int Done;
            public int Refused;
            public int FuelDone;
            public bool ReserveKept = true;
            public double FramesBack;
            public double LastFrames = -1;
            public int LastCompleted;
            public double FuelBefore;
            public bool BlockForced;
            public bool BlockResolved;
            public int BlockedNumber = -1;
            public string BlockText = "SIN CORTE";
        }

        /// <summary>
        /// Órdenes del mando logístico: muelle autorizado en el minuto 30; convoy rápido de palés cada
        /// 30 min al puesto de turno con 2 o más palés en el muelle; refinería sustituida, ampliación
        /// del patio y alta de una cisterna el día 3; cisterna cada 2 h; corte de vía forzado sobre el
        /// primer convoy en marcha a partir de 10 h de servicio del centro de convoyes.
        /// </summary>
        private static void ConvoyActions(GameManager g, int minute, ConvoyOps o)
        {
            if (o.Pending != null)
            {
                o.Attempts++;
                if (o.Pending.Result == ConvoyOrderResult.Done)
                {
                    o.Done++;
                    if (o.Pending.Kind == ConvoyKind.Fuel)
                    {
                        o.FuelDone++;
                        Convoy tanker = g.Context.Services.Get<ConvoyState>().Find(o.Pending.Number);
                        if (tanker == null || tanker.Liters > o.FuelBefore - o.Pending.KeepLiters + 1e-6) o.ReserveKept = false;
                    }
                }
                else
                {
                    o.Refused++;
                    string key = ConvoyOrderResults.Label(o.Pending.Result);
                    o.Reasons.TryGetValue(key, out int n);
                    o.Reasons[key] = n + 1;
                }

                o.Pending = null;
            }

            FleetState fleet = g.Context.Services.Get<FleetState>();
            ConvoyState state = g.Context.Services.Get<ConvoyState>();
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            DockState dock = g.Context.Services.Get<DockState>();
            GameCatalog catalog = fleet.Catalog;
            ItemId fuel = fleet.FuelItem;
            double reserve = ConvoyModel.ReserveOf(g);
            // Palés vacíos que regresan: aumento de existencias de armazones al cerrar convoyes.
            double frames = eco.Base.Get(dock.EmptyPallet);
            int completed = state.TotalCompleted;
            if (o.LastFrames >= 0 && completed > o.LastCompleted && frames > o.LastFrames) o.FramesBack += frames - o.LastFrames;
            o.LastFrames = frames;
            o.LastCompleted = completed;

            switch (minute)
            {
                case 30:
                    // Muelle autorizado temprano (como en los escenarios de rutas y flota): los convoyes son la única salida de la carga.
                    g.Context.Services.Get<UnlockState>().GrantSilently(DockState.Unlock);
                    g.Context.Services.Get<UnlockState>().GrantSilently(RouteNetworkState.Unlock);
                    break;
                case ConvoyTankerDay * 1440:
                    g.Context.Services.Get<UnlockState>().GrantSilently(FleetState.OwnFuelUnlock);
                    break;
                case ConvoyTankerDay * 1440 + 10:
                    UpgradeState upgrades = g.Context.Services.Get<UpgradeState>();
                    upgrades.SetLevel("upg.yard.bulk", Math.Max(8, upgrades.GetLevel("upg.yard.bulk")), g.Context.Modifiers);
                    break;
                case ConvoyTankerDay * 1440 + 11:
                    eco.Base.SetAmount(catalog.Items.Require(ItemKeys.Scrap), Math.Max(eco.Base.Get(catalog.Items.Require(ItemKeys.Scrap)), 1500));
                    eco.Base.SetAmount(catalog.Items.Require(ItemKeys.SpareParts), Math.Max(eco.Base.Get(catalog.Items.Require(ItemKeys.SpareParts)), 100));
                    g.Enqueue(new OrderVehicleCommand("veh.tanker"));
                    break;
            }

            // Refinería sustituida: el depósito de combustibles se repone cada 4 h desde el alta de la cisterna.
            if (minute > ConvoyTankerDay * 1440 && minute % 240 == 0) eco.Base.SetAmount(fuel, eco.Base.Capacity(fuel));

            if (!ConvoySystem.IsUnlocked(g.Context, fleet)) return;
            ForcedBlock(g, minute, o, state);
            if (minute % 120 == 60 && fleet.Units.Any(u => u.Definition.Cargo == CargoRestriction.LiquidOnly && u.Ready))
            {
                SectorDefinition target = catalog.Sectors[o.Turn++ % catalog.Sectors.Count];
                o.FuelBefore = eco.Base.Get(fuel);
                o.Pending = new QuickConvoyCommand(target.Id, ConvoyKind.Fuel, reserve);
                g.Enqueue(o.Pending);
                return;
            }

            if (minute % 30 != 0) return;
            int stocked = 0;
            foreach (PalletRule r in dock.Rules) stocked += (int)Math.Floor(eco.Base.Get(r.Pallet) + 1e-9);
            if (stocked < 2) return;
            SectorDefinition sector = catalog.Sectors[o.Turn++ % catalog.Sectors.Count];
            o.Pending = new QuickConvoyCommand(sector.Id, ConvoyKind.Pallets);
            g.Enqueue(o.Pending);
        }

        /// <summary>Corta el tramo del primer convoy en marcha tras 10 h de servicio del centro y sigue su despeje.</summary>
        private static void ForcedBlock(GameManager g, int minute, ConvoyOps o, ConvoyState state)
        {
            if (o.BlockForced)
            {
                if (o.BlockResolved) return;
                Convoy blocked = state.Find(o.BlockedNumber);
                if (blocked != null && blocked.Halt == ConvoyHalt.None && blocked.Moving && g.Log.FindLatestContaining(blocked.Label + " REANUDA LA MARCHA").IsValid)
                {
                    o.BlockResolved = true;
                    o.BlockText += " · REANUDA EN EL MIN " + minute;
                }

                return;
            }

            if (state.Minute < 600) return;
            RouteNetworkState routes = g.Context.Services.Get<RouteNetworkState>();
            foreach (Convoy c in state.Convoys)
            {
                if (c.Leg == null || c.Halt != ConvoyHalt.None || c.LegKm < 0.5 || c.Leg.Status == RouteStatus.Blocked) continue;
                if (!RouteIncidents.Block(g.Context, routes, c.Leg, 60, 1)) continue;
                o.BlockForced = true;
                o.BlockedNumber = c.Number;
                o.BlockText = c.Label + " EN " + c.Leg.Definition.Name + " A " + F(c.LegKm) + " KM, MIN " + minute;
                return;
            }
        }

        private static string ConvoyRefusals(GameManager game, out bool ok)
        {
            FleetState fleet = game.Context.Services.Get<FleetState>();
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            ConvoyState state = game.Context.Services.Get<ConvoyState>();
            FleetUnit ready = fleet.Units.FirstOrDefault(u => u.Ready && u.Definition.Cargo == CargoRestriction.General);
            FleetUnit busy = fleet.Units.FirstOrDefault(u => u.Status == FleetUnitStatus.Assigned);
            int serial = ready != null ? ready.Serial : 1;
            ItemId plt = eco.Catalog.Require(ItemKeys.Pallet9);
            double stock = eco.Base.Get(plt);
            var results = new List<(string Name, ConvoyOrderResult Got, ConvoyOrderResult Want)>
            {
                ("DESTINO INEXISTENTE", Dispatch(game, "sec.none", new[] { serial }, (ItemKeys.Pallet9, 1)), ConvoyOrderResult.Invalid),
                ("SIN CARGA", Dispatch(game, "sec.north_bridge", new[] { serial }), ready != null ? ConvoyOrderResult.NoCargo : ConvoyOrderResult.UnitNotReady),
                ("CHATARRA EN CONVOY", Dispatch(game, "sec.north_bridge", new[] { serial }, (ItemKeys.Scrap, 1)), ready != null ? ConvoyOrderResult.NotCargo : ConvoyOrderResult.UnitNotReady),
                ("PALÉS SIN EXISTENCIAS", Dispatch(game, "sec.north_bridge", new[] { serial }, (ItemKeys.Pallet9, stock + 5)), ready != null ? ConvoyOrderResult.NoStock : ConvoyOrderResult.UnitNotReady),
            };
            if (busy != null) results.Add(("UNIDAD EN CONVOY", Dispatch(game, "sec.north_bridge", new[] { busy.Serial }, (ItemKeys.Pallet9, 1)), ConvoyOrderResult.UnitNotReady));
            ok = results.All(r => r.Got == r.Want) && state.Convoys.All(c => c.Number < state.NextNumber);
            return "RECHAZOS: " + string.Join(" · ", results.Select(r => r.Name + " → " + ConvoyOrderResults.Label(r.Got)));
        }

        private static ConvoyOrderResult Dispatch(GameManager game, string sector, int[] serials, params (string, double)[] cargo)
        {
            var cmd = new DispatchConvoyCommand(sector, serials, cargo);
            game.Enqueue(cmd);
            game.Step(1);
            return cmd.Result;
        }
    }
}
