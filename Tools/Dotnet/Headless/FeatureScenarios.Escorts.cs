using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Data;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int EscortDays = 4;

        private const int EscortReloadMinute = 2 * 1440;

        /// <summary>
        /// 0.0.31: escoltas armadas en flujo real, con los riesgos de catálogo. Dos campañas con la
        /// misma semilla y la misma flota (dotación inicial más dos vehículos de escolta encargados en
        /// el minuto 2): la columna ESCOLTADA con política SIEMPRE y la columna testigo con política
        /// NUNCA. El Alto Mando repone cada 3 h palés, repuestos, gasóleo y cajas de 7.62 mm; dos veces
        /// por hora el centro despacha la orden rápida de palés a los puestos de más amenaza (HC, ZI,
        /// AD, CE). Comprueba el alta y el rearme de las escoltas, su agregado automático, los combates
        /// (rechazados sin pérdida, contenidos), la conservación de la munición (cargada = a bordo +
        /// gastada), menos carga perdida por convoy que la columna testigo, el panel, la gemela guardada
        /// con escoltas en ruta y el coste.
        /// </summary>
        private static void Escorts(Report report, ulong seed)
        {
            GameManager escorted = Program.CreateGame(seed);
            escorted.Start();
            GameManager control = Program.CreateGame(seed);
            control.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            var ops = new Dictionary<GameManager, EscortOps>
            {
                [escorted] = new EscortOps { Policy = EscortPolicy.Always },
                [control] = new EscortOps { Policy = EscortPolicy.Never },
                [twin] = new EscortOps { Policy = EscortPolicy.Always },
            };
            int tps = escorted.Config.TicksPerSecond;
            var tracks = new Dictionary<int, EscortTrack>();
            int fights = 0, repelledWithLoss = 0, haltOutOfRange = 0, ammoChecks = 0, ammoErrors = 0, notReadyLeft = 0;
            string ammoError = "NINGUNO";
            var model = new ConvoyModel();
            var fleetModel = new FleetModel();
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;
            int armedMinute = -1;

            for (int minute = 1; minute <= EscortDays * 1440; minute++)
            {
                foreach (GameManager g in new[] { escorted, control, twin }) EscortActions(g, minute, ops[g]);
                escorted.Step(tps);
                control.Step(tps);
                twin.Step(tps);
                ConvoyState state = escorted.Context.Services.Get<ConvoyState>();
                FleetState fleet = escorted.Context.Services.Get<FleetState>();
                if (armedMinute < 0 && fleet.Units.Count(u => u.Definition.EscortOnly && u.Ready) >= 2) armedMinute = minute;

                // Munición: lo cargado en el parque está a bordo o se gastó en combate.
                ammoChecks++;
                double aboard = fleet.Units.Sum(u => u.Ammo);
                if (Math.Abs(fleet.AmmoLoaded - aboard - state.TotalEscortBoxes) > 1e-6)
                {
                    ammoErrors++;
                    ammoError = "MIN " + minute + ": " + F(fleet.AmmoLoaded) + " CARGADAS ≠ " + F(aboard) + " A BORDO + " + F(state.TotalEscortBoxes) + " GASTADAS";
                }

                foreach (Convoy c in state.Convoys)
                {
                    EscortTrack t;
                    if (!tracks.TryGetValue(c.Number, out t))
                    {
                        t = new EscortTrack();
                        tracks[c.Number] = t;
                        foreach (int serial in c.Serials)
                        {
                            FleetUnit u = fleet.Unit(serial);
                            if (u != null && u.Definition.EscortOnly && u.AmmoFraction + 1e-9 < FleetState.ReadyAmmoFraction) notReadyLeft++;
                        }
                    }

                    if (c.Ambushes > t.Ambushes)
                    {
                        if (c.EscortBoxes > t.Boxes + 1e-9)
                        {
                            fights++;
                            bool repelled = state.TotalRepelled > t.Repelled;
                            if (repelled && c.LostKg > t.LostKg + 1e-9) repelledWithLoss++;
                            if (c.HaltTotal < Math.Round(ConvoyHazards.MinContactMinutes * ConvoyHazards.RepelledFactor) - 1e-9
                                || c.HaltTotal > Math.Round(ConvoyHazards.MaxContactMinutes * ConvoyHazards.ContainedFactor) + 1e-9) haltOutOfRange++;
                        }

                        t.Ambushes = c.Ambushes;
                    }

                    t.Boxes = c.EscortBoxes;
                    t.LostKg = c.LostKg;
                    t.Repelled = state.TotalRepelled;
                }

                if (!reloaded && minute >= EscortReloadMinute)
                {
                    ConvoyState twinState = twin.Context.Services.Get<ConvoyState>();
                    FleetState twinFleet = twin.Context.Services.Get<FleetState>();
                    Convoy guarded = twinState.Convoys.FirstOrDefault(c => c.Phase == ConvoyPhase.Outbound && ConvoyHazards.Escort(twinFleet, c.Serials) != null);
                    if (guarded != null || minute >= (EscortDays - 1) * 1440)
                    {
                        reloaded = true;
                        reloadMinute = minute;
                        FleetUnit guard = guarded != null ? ConvoyHazards.Escort(twinFleet, guarded.Serials) : null;
                        reloadState = guarded != null ? guarded.Label + " EN RUTA CON " + guard.Callsign + " (" + ConvoyModel.AmmoOf(guard) + ")" : "SIN CONVOY ESCOLTADO EN RUTA";
                        var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                        saves.Save(twin, SaveReason.Manual);
                        LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                        FleetUnit restored = load.Game != null && guard != null ? load.Game.Context.Services.Get<FleetState>().Find(guard.Callsign) : null;
                        reloadMatches = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0 && load.Game.ComputeStateHash() == twin.ComputeStateHash()
                            && guard != null && restored != null && Math.Abs(restored.Ammo - guard.Ammo) < 1e-12
                            && load.Game.Context.Services.Get<ConvoyState>().EscortPolicy == EscortPolicy.Always;
                        EscortOps o = ops[twin];
                        ops.Remove(twin);
                        twin.Dispose();
                        twin = load.Game;
                        ops[twin] = o;
                    }
                }
            }

            ConvoyState a = escorted.Context.Services.Get<ConvoyState>();
            ConvoyState b = control.Context.Services.Get<ConvoyState>();
            FleetState fa = escorted.Context.Services.Get<FleetState>();
            FleetState fb = control.Context.Services.Get<FleetState>();
            GameCatalog cat = a.Catalog;
            EscortOps oa = ops[escorted];
            EscortOps ob = ops[control];
            double lossA = a.TotalDispatched > 0 ? a.TotalLostKg / a.TotalDispatched : 0;
            double lossB = b.TotalDispatched > 0 ? b.TotalLostKg / b.TotalDispatched : 0;
            double rateA = a.TotalKm > 0 ? a.TotalAmbushes * 1000 / a.TotalKm : 0;
            double rateB = b.TotalKm > 0 ? b.TotalAmbushes * 1000 / b.TotalKm : 0;
            ItemId box = cat.Items.Require(ItemKeys.Box762);
            Line("ESCOLTAS DE ALTA Y ARMADAS EN EL MIN " + armedMinute + " · CAJAS CARGADAS EN EL PARQUE: " + F(fa.AmmoLoaded) + " · A BORDO AL CIERRE: "
                + string.Join(", ", fa.Units.Where(u => u.Definition.Escort != null).Select(u => u.Callsign + " " + ConvoyModel.AmmoOf(u))));
            Line("COLUMNA ESCOLTADA (SIEMPRE): " + a.TotalDispatched + " CONVOYES, " + oa.Added + " ESCOLTAS AGREGADAS, " + oa.Refused + " ÓRDENES RECHAZADAS · " + a.TotalAmbushes
                + " EMBOSCADAS (" + F(rateA) + " POR 1000 KM) · " + a.TotalRepelled + " RECHAZADAS, " + a.TotalContained + " CONTENIDAS · " + F(a.TotalEscortBoxes)
                + " CAJAS GASTADAS · PERDIDO " + FleetSystem.Tonnes(a.TotalLostKg) + " (" + F(lossA) + " KG POR CONVOY) · ENTREGADO " + FleetSystem.Tonnes(a.TotalKg));
            Line("COLUMNA TESTIGO (NUNCA): " + b.TotalDispatched + " CONVOYES, " + ob.Added + " ESCOLTAS AGREGADAS, " + ob.Refused + " ÓRDENES RECHAZADAS · " + b.TotalAmbushes
                + " EMBOSCADAS (" + F(rateB) + " POR 1000 KM) · PERDIDO " + FleetSystem.Tonnes(b.TotalLostKg) + " (" + F(lossB) + " KG POR CONVOY) · ENTREGADO " + FleetSystem.Tonnes(b.TotalKg));
            Line("COMBATES OBSERVADOS: " + fights + " · " + repelledWithLoss + " RECHAZADOS CON PÉRDIDA · " + haltOutOfRange + " DETENCIONES FUERA DE MARGEN · "
                + notReadyLeft + " ESCOLTAS SALIDAS SIN MEDIA DOTACIÓN");
            Line("MUNICIÓN: " + ammoChecks + " MINUTOS COMPROBADOS, " + ammoErrors + " DESCUADRES (" + ammoError + ") · GASTO POR ARTÍCULO: "
                + string.Join(", ", a.Expended.Select(l => ConvoyPlanner.AmountText(cat, l.Item, l.Amount))));
            Line("CHASIS AL CIERRE (ESCOLTADA): " + string.Join(" · ", fa.Units.Select(u => u.Callsign + " " + F(u.Condition * 100) + " %")));
            Line("CHASIS AL CIERRE (TESTIGO): " + string.Join(" · ", fb.Units.Select(u => u.Callsign + " " + F(u.Condition * 100) + " %")));
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);
            model.Refresh(escorted);
            fleetModel.Refresh(escorted);
            Line(model.PolicyText);
            Line(model.EscortText);
            Line(model.EscortRecordText);
            Line(model.IncidentText);
            foreach (ConvoySectorRow row in model.Sectors) Line("  " + row.Name + ": " + row.RiskText);
            foreach (FleetUnitRow row in fleetModel.Units.Where(u => u.Escort)) Line("  " + row.Callsign + ": " + row.StatusText + " · " + row.AmmoText);
            foreach (string fragment in new[] { "RECHAZA EL ATAQUE", "CONTIENE EL ATAQUE", "EN FORMACIÓN PARA", "SIN MUNICIÓN" })
            {
                Line(escorted.Log.FindLatestContaining(fragment).Message ?? "SIN MENSAJE: " + fragment);
            }

            report.Check("ESCOLTAS: dos vehículos de escolta de alta, rearmados con las cajas de la base y agregados por la política SIEMPRE (NUNCA no agrega)",
                armedMinute > 0 && oa.Added >= 10 && ob.Added == 0 && fa.AmmoLoaded >= 16 && notReadyLeft == 0
                && escorted.Context.Counters.Get(LogisticsCounters.EscortRearmed) == fa.AmmoLoaded);
            report.Check("ESCOLTAS: combate en flujo real (rechazados sin pérdida, contenidos) con detenciones en margen",
                fights >= 3 && a.TotalRepelled >= 1 && a.TotalRepelled + a.TotalContained == fights && repelledWithLoss == 0 && haltOutOfRange == 0
                && escorted.Context.Counters.Get(LogisticsCounters.EscortRepelled) == a.TotalRepelled
                && escorted.Context.Counters.Get(LogisticsCounters.EscortContained) == a.TotalContained
                && b.TotalRepelled == 0 && b.TotalContained == 0);
            report.Check("ESCOLTAS: munición conservada (cargada = a bordo + gastada) y gasto por artículo cuadrado",
                ammoErrors == 0 && a.TotalEscortBoxes >= fights && Math.Abs(a.ExpendedAmount(box) - a.TotalEscortBoxes) < 1e-9
                && Math.Abs(escorted.Context.Counters.Get(LogisticsCounters.EscortBoxes) - a.TotalEscortBoxes) < 1e-9);
            report.Check("ESCOLTAS: la columna escoltada pierde menos carga por convoy que la testigo",
                b.TotalLostKg > 0 && lossA < lossB);
            report.Check("ESCOLTAS: panel con política, escoltas y balance de combates; flota con dotación de munición",
                model.PolicyText.StartsWith("POLÍTICA DE ESCOLTA: SIEMPRE", StringComparison.Ordinal) && model.EscortRecordText.StartsWith("COMBATES DE ESCOLTA: ", StringComparison.Ordinal)
                && fleetModel.Units.Count(u => u.Escort && u.AmmoText.StartsWith("DOTACIÓN ", StringComparison.Ordinal)) >= 2);
            report.Check("ESCOLTAS: gemela guardada con una escolta en ruta, idéntica hasta el final",
                reloadMatches && escorted.ComputeStateHash() == twin.ComputeStateHash());

            long measured = tps * 600L;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            twin.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON ESCOLTAS: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO");
            report.Check("ESCOLTAS: coste estable (< 60 µs y < 96 B por ciclo)", usPerTick < 60 && bytesPerTick < 96);
            escorted.Dispose();
            control.Dispose();
            twin.Dispose();
        }

        /// <summary>Seguimiento de un convoy en el escenario de escoltas.</summary>
        private sealed class EscortTrack
        {
            public int Ambushes;
            public double Boxes;
            public double LostKg;
            public int Repelled;
        }

        /// <summary>Mando logístico del escenario de escoltas.</summary>
        private sealed class EscortOps
        {
            public readonly List<QuickConvoyCommand> Pending = new List<QuickConvoyCommand>();
            public EscortPolicy Policy;
            public int Turn;
            public int Added;
            public int Refused;
        }

        /// <summary>
        /// Minuto 1: centro de rutas, autorización de escoltas, material del Alto Mando para dos
        /// vehículos de escolta, política de la columna y orden rápida de 8 palés. Minuto 2: encargo de
        /// las escoltas. Cada 3 h: dos calibres de palés, repuestos, gasóleo y cajas de 7.62 mm hasta 16.
        /// Minutos 5 y 35 de cada hora: orden rápida de palés al puesto de turno.
        /// </summary>
        private static void EscortActions(GameManager g, int minute, EscortOps o)
        {
            foreach (QuickConvoyCommand cmd in o.Pending)
            {
                if (cmd.Result == ConvoyOrderResult.Done) o.Added += cmd.AddedEscorts;
                else o.Refused++;
            }

            o.Pending.Clear();
            FleetState fleet = g.Context.Services.Get<FleetState>();
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            GameCatalog catalog = g.Context.Services.Get<GameCatalog>();
            Stockpile stock = eco.Base;
            if (minute == 1)
            {
                UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently("unl.fleet.escort");
                foreach ((string key, double amount) in new[] { (ItemKeys.Scrap, 1400.0), (ItemKeys.Brass, 120.0), (ItemKeys.SpareParts, 60.0) })
                {
                    ItemId item = catalog.Items.Require(key);
                    if (stock.Capacity(item) < amount) stock.SetCapacity(item, amount);
                    stock.SetAmount(item, amount);
                }

                g.Enqueue(new SetEscortPolicyCommand(o.Policy, 1));
                g.Enqueue(new SetConvoyLoadCommand(8, ConvoyState.DefaultLiters));
                return;
            }

            if (minute == 2)
            {
                g.Enqueue(new OrderVehicleCommand("veh.escort"));
                g.Enqueue(new OrderVehicleCommand("veh.escort"));
            }

            if (minute % 180 == 3)
            {
                string[] pallets = { ItemKeys.Pallet762, ItemKeys.Pallet9, ItemKeys.Pallet556, ItemKeys.Pallet127 };
                for (int k = 0; k < 2; k++)
                {
                    ItemId plt = catalog.Items.Require(pallets[(minute / 180 + k) % pallets.Length]);
                    stock.SetAmount(plt, stock.Capacity(plt));
                }

                ItemId parts = catalog.Items.Require(ItemKeys.SpareParts);
                stock.SetAmount(parts, stock.Capacity(parts));
                stock.SetAmount(fleet.FuelItem, stock.Capacity(fleet.FuelItem));
                ItemId ammo = catalog.Items.Require(ItemKeys.Box762);
                if (stock.Capacity(ammo) < 16) stock.SetCapacity(ammo, 16);
                if (stock.Get(ammo) < 16) stock.SetAmount(ammo, 16);
            }

            if ((minute % 60 != 5 && minute % 60 != 35) || !ConvoySystem.IsUnlocked(g.Context, fleet)) return;
            var cmdQuick = new QuickConvoyCommand(RiskSectors[o.Turn++ % RiskSectors.Length], ConvoyKind.Pallets);
            g.Enqueue(cmdQuick);
            o.Pending.Add(cmdQuick);
        }
    }
}
