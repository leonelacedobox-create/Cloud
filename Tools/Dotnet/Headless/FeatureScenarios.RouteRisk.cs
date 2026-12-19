using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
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
        private const int RiskDays = 4;

        private const int RiskReloadMinute = 2 * 1440;

        private static readonly string[] RiskSectors = { "sec.central_hospital", "sec.industrial_zone", "sec.airfield", "sec.east_containment" };

        /// <summary>
        /// 0.0.30: riesgo en ruta en flujo real, con los riesgos de catálogo (sin forzar). Cuatro días
        /// con el centro de rutas constituido en el minuto 1 y un camión blindado encargado a la nave.
        /// El Alto Mando repone cada 3 h palés de dos calibres, repuestos y gasóleo; cada hora el mando
        /// logístico despacha a los puestos de más amenaza (HC, ZI, AD, CE) lo que tenga listo: el
        /// camión 6x6 y las camionetas sin escolta, el blindado (armado con cajas de 7.62 mm desde la
        /// 0.0.31) como convoy escoltado, con repuestos a bordo en todos. Comprueba emboscadas con y sin
        /// escolta (rechazadas sin pérdida o contenidas por el fuego del blindado), conservación
        /// de la carga por convoy, detenciones de contacto y de reparación dentro de sus márgenes y sin
        /// avance, averías y remolque, contadores y partes, el panel con el riesgo por itinerario según
        /// la fase del día, la gemela guardada en plena detención por contacto y el coste.
        /// </summary>
        private static void RouteRisk(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            game.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            var ops = new Dictionary<GameManager, RiskOps> { [game] = new RiskOps(), [twin] = new RiskOps() };
            int tps = game.Config.TicksPerSecond;
            var tracks = new Dictionary<int, RiskTrack>();
            int conservationChecks = 0, conservationErrors = 0, massChecks = 0, massErrors = 0, holdChecks = 0, holdErrors = 0;
            int escortedAmbushes = 0, bareAmbushes = 0, contactOutOfRange = 0, repairOutOfRange = 0, escortedLostEvents = 0;
            int repairsWithParts = 0, repairsBare = 0, towings = 0;
            double contactEscorted = 0, contactBare = 0, repairPartsMinutes = 0, repairBareMinutes = 0, bareLostKg = 0;
            string conservationError = "NINGUNO", massError = "NINGUNO";
            var riskByPhase = new Dictionary<DayPhase, double>();
            var model = new ConvoyModel();
            int riskTexts = 0, highRiskSamples = 0;
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;

            for (int minute = 1; minute <= RiskDays * 1440; minute++)
            {
                foreach (GameManager g in new[] { game, twin }) RiskActions(g, minute, ops[g]);
                game.Step(tps);
                twin.Step(tps);
                ConvoyState state = game.Context.Services.Get<ConvoyState>();
                FleetState fleet = game.Context.Services.Get<FleetState>();
                RouteNetworkState network = game.Context.Services.Get<RouteNetworkState>();
                GameCatalog catalog = state.Catalog;
                ItemId parts = catalog.Items.Require(ItemKeys.SpareParts);

                foreach (Convoy c in state.Convoys)
                {
                    RiskTrack t;
                    if (!tracks.TryGetValue(c.Number, out t))
                    {
                        t = new RiskTrack { Escorted = ConvoyHazards.Escort(fleet, c.Serials) != null, Fought = c.EscortBoxes };
                        foreach (ConvoyLoad l in c.Cargo) t.Sent[l.Item.Index] = (t.Sent.TryGetValue(l.Item.Index, out double n) ? n : 0) + l.Amount;
                        tracks[c.Number] = t;
                    }

                    // Nueva emboscada o avería desde el minuto anterior.
                    if (c.Ambushes > t.Ambushes)
                    {
                        // La escolta combatió si gastó munición en este contacto (rechazado ×0,5 o contenido ×0,75).
                        if (c.EscortBoxes > t.Fought + 1e-9)
                        {
                            escortedAmbushes++;
                            contactEscorted += c.HaltTotal;
                            if (c.LostKg > t.LostKg + 1e-9) escortedLostEvents++;
                            if (c.HaltTotal < Math.Round(ConvoyHazards.MinContactMinutes * ConvoyHazards.RepelledFactor) - 1e-9
                                || c.HaltTotal > Math.Round(ConvoyHazards.MaxContactMinutes * ConvoyHazards.ContainedFactor) + 1e-9) contactOutOfRange++;
                        }
                        else
                        {
                            bareAmbushes++;
                            contactBare += c.HaltTotal;
                            if (c.HaltTotal < ConvoyHazards.MinContactMinutes - 1e-9 || c.HaltTotal > ConvoyHazards.MaxContactMinutes + 1e-9) contactOutOfRange++;
                        }

                        t.Ambushes = c.Ambushes;
                        t.Fought = c.EscortBoxes;
                    }

                    if (c.Breakdowns > t.Breakdowns)
                    {
                        bool withParts = c.PartsUsed > t.PartsUsed + 1e-9;
                        double min = ConvoyHazards.MinRepairMinutes * (withParts ? ConvoyHazards.PartsRepairFactor : 1);
                        double max = ConvoyHazards.MaxRepairMinutes * (withParts ? ConvoyHazards.PartsRepairFactor : 1);
                        if (c.Halt == ConvoyHalt.Repair && (c.HaltTotal < min - 1e-9 || c.HaltTotal > max + 1e-9)) repairOutOfRange++;
                        if (withParts)
                        {
                            repairsWithParts++;
                            repairPartsMinutes += c.HaltTotal;
                        }
                        else
                        {
                            repairsBare++;
                            repairBareMinutes += c.HaltTotal;
                        }

                        t.Breakdowns = c.Breakdowns;
                    }

                    if (c.Towing && !t.Towing) towings++;
                    t.Towing = c.Towing;
                    t.PartsUsed = c.PartsUsed;
                    t.LostKg = c.LostKg;
                    t.Fought = c.EscortBoxes;

                    // Sin avance mientras dura la detención por contacto o avería.
                    if (t.Holding && c.Holding && t.HaltMinutes > 1 + 1e-9)
                    {
                        holdChecks++;
                        if (Math.Abs(c.Km - t.Km) > 1e-9) holdErrors++;
                    }

                    t.Holding = c.Holding;
                    t.HaltMinutes = c.HaltMinutes;
                    t.Km = c.Km;

                    // Masa de ida = carga que viaja + tara de bidones; reparto entre unidades cuadrado.
                    if (c.Phase == ConvoyPhase.Outbound)
                    {
                        massChecks++;
                        double expected = ConvoySystem.MassOf(catalog.Items, c.Cargo) + c.TareKg;
                        if (Math.Abs(expected - c.MassKg) > 1e-6 || Math.Abs(c.UnitLoadKg.Sum() - c.MassKg) > 1e-6)
                        {
                            massErrors++;
                            massError = c.Label + ": " + F(c.MassKg) + " KG ANOTADOS · " + F(expected) + " KG A BORDO";
                        }
                    }

                    // Al llegar al puesto: cargado = lo que llega + lo perdido + lo gastado en reparaciones.
                    if (c.Phase == ConvoyPhase.Unloading && !t.Conserved)
                    {
                        t.Conserved = true;
                        conservationChecks++;
                        foreach (KeyValuePair<int, double> kv in t.Sent)
                        {
                            var item = new ItemId(kv.Key);
                            double aboard = c.Cargo.Where(l => l.Item.Index == kv.Key).Sum(l => l.Amount);
                            double lost = c.Lost.Where(l => l.Item.Index == kv.Key).Sum(l => l.Amount);
                            double used = kv.Key == parts.Index ? c.PartsUsed : 0;
                            if (Math.Abs(aboard + lost + used - kv.Value) > 1e-6)
                            {
                                conservationErrors++;
                                conservationError = c.Label + " " + catalog.Items[item].Id + ": " + F(kv.Value) + " CARGADO ≠ " + F(aboard) + " + " + F(lost) + " + " + F(used);
                            }
                        }
                    }
                }

                foreach (KeyValuePair<int, RiskTrack> kv in tracks)
                {
                    if (kv.Value.Closed || state.Find(kv.Key) != null) continue;
                    kv.Value.Closed = true;
                    if (!kv.Value.Escorted) bareLostKg += kv.Value.LostKg;
                }

                if (minute % 60 == 30)
                {
                    model.Refresh(game);
                    foreach (ConvoySectorRow row in model.Sectors)
                    {
                        if (!row.Reachable) continue;
                        if (row.RiskText.StartsWith("RIESGO DE CONTACTO ", StringComparison.Ordinal)) riskTexts++;
                        if (row.RiskHigh) highRiskSamples++;
                        if (row.SectorId == "sec.east_containment")
                        {
                            riskByPhase.TryGetValue(network.Phase, out double r);
                            riskByPhase[network.Phase] = Math.Max(r, row.Risk);
                        }
                    }
                }

                if (!reloaded && minute >= RiskReloadMinute)
                {
                    ConvoyState twinState = twin.Context.Services.Get<ConvoyState>();
                    Convoy held = twinState.Convoys.FirstOrDefault(c => c.Halt == ConvoyHalt.Contact && c.HaltMinutes > 2);
                    if (held != null || minute >= (RiskDays - 1) * 1440)
                    {
                        reloaded = true;
                        reloadMinute = minute;
                        reloadState = held != null ? held.Label + " DETENIDO POR CONTACTO, " + FleetSystem.Hours(held.HaltMinutes) + " PARA REANUDAR" : "SIN CONVOY EN CONTACTO";
                        var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                        saves.Save(twin, SaveReason.Manual);
                        LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                        Convoy restored = load.Game != null && held != null ? load.Game.Context.Services.Get<ConvoyState>().Find(held.Number) : null;
                        reloadMatches = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0 && load.Game.ComputeStateHash() == twin.ComputeStateHash()
                            && held != null && restored != null && restored.Halt == ConvoyHalt.Contact && Math.Abs(restored.HaltMinutes - held.HaltMinutes) < 1e-12;
                        RiskOps o = ops[twin];
                        ops.Remove(twin);
                        twin.Dispose();
                        twin = load.Game;
                        ops[twin] = o;
                    }
                }
            }

            ConvoyState final = game.Context.Services.Get<ConvoyState>();
            FleetState finalFleet = game.Context.Services.Get<FleetState>();
            GameCatalog cat = final.Catalog;
            RiskOps main = ops[game];
            double counterLost = game.Context.Counters.Get(LogisticsCounters.ConvoyLostKg);
            double trackedLost = tracks.Values.Sum(t => t.LostKg);
            Line("DESPACHOS: " + main.Done + " CONVOYES (" + main.EscortedDone + " ESCOLTADOS POR EL BLINDADO) · " + main.Refused + " RECHAZADOS · BLINDADO DE ALTA EN EL MIN "
                + main.ArmoredMinute);
            Line("EMBOSCADAS: " + final.TotalAmbushes + " (" + bareAmbushes + " SIN ESCOLTA, " + escortedAmbushes + " CON FUEGO DE ESCOLTA: " + final.TotalRepelled + " RECHAZADAS, "
                + final.TotalContained + " CONTENIDAS, " + escortedLostEvents + " CON PÉRDIDA; " + F(final.TotalEscortBoxes) + " CAJAS GASTADAS) · CARGA PERDIDA "
                + FleetSystem.Tonnes(final.TotalLostKg) + " · DETENCIÓN MEDIA " + (bareAmbushes > 0 ? F(contactBare / bareAmbushes) : "—") + " MIN SIN ESCOLTA, "
                + (escortedAmbushes > 0 ? F(contactEscorted / escortedAmbushes) : "—") + " MIN CON ESCOLTA");
            Line("PERDIDO: " + string.Join(", ", final.Lost.Select(l => ConvoyPlanner.AmountText(cat, l.Item, l.Amount))));
            Line("AVERÍAS: " + final.TotalBreakdowns + " · " + repairsWithParts + " CON REPUESTOS A BORDO (" + (repairsWithParts > 0 ? F(repairPartsMinutes / repairsWithParts) : "—")
                + " MIN DE MEDIA) · " + repairsBare + " SIN REPUESTOS (" + (repairsBare > 0 ? F(repairBareMinutes / repairsBare) : "—") + " MIN) · " + towings + " CONVOYES A REMOLQUE · "
                + F(final.TotalPartsUsed) + " LOTES CONSUMIDOS");
            Line("CONSERVACIÓN: " + conservationChecks + " LLEGADAS COMPROBADAS · " + conservationErrors + " DESCUADRES (" + conservationError + ") · MASA "
                + massChecks + " MUESTRAS, " + massErrors + " DESCUADRES (" + massError + ") · " + holdChecks + " MINUTOS DETENIDOS, " + holdErrors + " CON AVANCE");
            Line("RIESGO CE IDA Y VUELTA POR FASE: " + string.Join(" · ", riskByPhase.OrderBy(kv => kv.Key).Select(kv => kv.Key.ToLabel() + " " + F(kv.Value * 100) + " %"))
                + " · " + highRiskSamples + " MUESTRAS DE RIESGO ALTO");
            Line("CHASIS AL CIERRE: " + string.Join(" · ", finalFleet.Units.Select(u => u.Callsign + " " + F(u.Condition * 100) + " %")));
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);
            model.Refresh(game);
            foreach (ConvoySectorRow row in model.Sectors) Line("  " + row.Name + ": " + row.RiskText);
            foreach (ConvoyRow row in model.Convoys) Line("  " + row.Title + ": " + row.PhaseText + " · " + row.RiskText + (row.IncidentText.Length > 0 ? " · " + row.IncidentText : string.Empty));
            Line(model.EscortText);
            Line(model.IncidentText);
            foreach (string fragment in new[] { "SIN ESCOLTA. PERDIDOS", "LA ESCOLTA (", "AVERÍA EN", "REPUESTOS DE LA CARGA", "REAGRUPADO TRAS EL CONTACTO",
                "REPARADO EN RUTA", "INCIDENCIAS EN RUTA" })
            {
                Line(game.Log.FindLatestContaining(fragment).Message ?? "SIN MENSAJE: " + fragment);
            }

            LogEntry contact = game.Log.FindLatestContaining("CONTACTO: CONVOY");
            report.Check("RIESGO: emboscadas en flujo real con y sin escolta; el blindado armado combate: rechazadas sin pérdida, contenidas con pérdida acotada",
                bareAmbushes >= 3 && escortedAmbushes >= 1 && final.TotalRepelled + final.TotalContained == escortedAmbushes && escortedLostEvents <= final.TotalContained
                && bareLostKg > 0 && final.TotalAmbushes == bareAmbushes + escortedAmbushes && final.TotalEscortBoxes >= escortedAmbushes);
            report.Check("RIESGO: conservación por convoy (cargado = llega + perdido + repuestos gastados) y masa de ida cuadrada",
                conservationChecks >= 20 && conservationErrors == 0 && massChecks > 100 && massErrors == 0);
            report.Check("RIESGO: detenciones de contacto (menores con escolta) y de reparación (mitad con repuestos) en margen y sin avance",
                contactOutOfRange == 0 && repairOutOfRange == 0 && holdChecks > 50 && holdErrors == 0
                && (escortedAmbushes == 0 || bareAmbushes == 0 || contactEscorted / escortedAmbushes < contactBare / bareAmbushes));
            report.Check("RIESGO: averías en ruta reparadas con los repuestos de la carga",
                final.TotalBreakdowns >= 3 && repairsWithParts >= 1 && Math.Abs(final.TotalPartsUsed - repairsWithParts * ConvoyHazards.RepairParts) < 1e-9);
            report.Check("RIESGO: contadores, totales y partes de radio coherentes",
                Math.Abs(counterLost - final.TotalLostKg) < 1e-6 && Math.Abs(trackedLost - final.TotalLostKg) < 1e-6
                && game.Context.Counters.Get(LogisticsCounters.ConvoyAmbushes) == final.TotalAmbushes
                && game.Context.Counters.Get(LogisticsCounters.ConvoyBreakdowns) == final.TotalBreakdowns
                && contact.IsValid && contact.Precedence == Precedence.Immediate
                && Math.Abs(final.Lost.Sum(l => l.Amount * cat.Items[l.Item].UnitMassKg) - final.TotalLostKg) < final.TotalLostKg * 0.05 + 1e-6);
            report.Check("RIESGO: panel con riesgo de contacto por itinerario (mayor de noche), escolta e incidencias",
                riskTexts > 100 && riskByPhase.TryGetValue(DayPhase.Night, out double night) && riskByPhase.TryGetValue(DayPhase.Day, out double day) && night > day
                && model.IncidentText.StartsWith("INCIDENCIAS EN RUTA: ", StringComparison.Ordinal) && model.EscortText.Length > 0);
            report.Check("RIESGO: gemela guardada en plena detención por contacto, idéntica hasta el final",
                reloadMatches && game.ComputeStateHash() == twin.ComputeStateHash());

            long measured = tps * 600L;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            twin.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON RIESGO EN RUTA: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO");
            report.Check("RIESGO: coste estable (< 60 µs y < 96 B por ciclo)", usPerTick < 60 && bytesPerTick < 96);
            game.Dispose();
            twin.Dispose();
        }

        /// <summary>Seguimiento de un convoy en el escenario de riesgo.</summary>
        private sealed class RiskTrack
        {
            public readonly Dictionary<int, double> Sent = new Dictionary<int, double>();
            public bool Escorted;
            public double Fought;
            public int Ambushes;
            public int Breakdowns;
            public double PartsUsed;
            public double LostKg;
            public bool Towing;
            public bool Holding;
            public double HaltMinutes;
            public double Km;
            public bool Conserved;
            public bool Closed;
        }

        /// <summary>Mando logístico del escenario de riesgo, igual en la gemela.</summary>
        private sealed class RiskOps
        {
            public readonly List<(DispatchConvoyCommand Command, bool Escorted)> Pending = new List<(DispatchConvoyCommand, bool)>();
            public int Turn;
            public int Done;
            public int EscortedDone;
            public int Refused;
            public int ArmoredMinute = -1;
        }

        /// <summary>
        /// Minuto 1: centro de rutas y encargo del blindado (material del Alto Mando). Cada 3 h: palés de
        /// dos calibres, repuestos y gasóleo. Cada hora: TTE-01 con 10 palés y 20 lotes, camionetas con 2
        /// palés y 10 lotes, BLD-01 escoltado con 6 palés y 20 lotes, cada uno al puesto de turno. Las cajas
        /// de 7.62 mm de la base se reponen hasta 12 para el rearme del blindado.
        /// </summary>
        private static void RiskActions(GameManager g, int minute, RiskOps o)
        {
            foreach ((DispatchConvoyCommand cmd, bool escorted) in o.Pending)
            {
                if (cmd.Result == ConvoyOrderResult.Done)
                {
                    o.Done++;
                    if (escorted) o.EscortedDone++;
                }
                else
                {
                    o.Refused++;
                }
            }

            o.Pending.Clear();
            FleetState fleet = g.Context.Services.Get<FleetState>();
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            GameCatalog catalog = g.Context.Services.Get<GameCatalog>();
            Stockpile stock = eco.Base;
            UnlockState unlocks = g.Context.Services.Get<UnlockState>();
            if (minute == 1)
            {
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently("unl.fleet.armored");
                foreach ((string key, double amount) in new[] { (ItemKeys.Scrap, 2400.0), (ItemKeys.Brass, 200.0), (ItemKeys.SpareParts, 120.0) })
                {
                    ItemId item = catalog.Items.Require(key);
                    if (stock.Capacity(item) < amount) stock.SetCapacity(item, amount);
                    stock.SetAmount(item, amount);
                }

                return;
            }

            if (minute == 2) g.Enqueue(new OrderVehicleCommand("veh.armored"));
            if (o.ArmoredMinute < 0 && fleet.Find("BLD-01") != null) o.ArmoredMinute = minute;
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
                if (stock.Get(ammo) < 12) stock.SetAmount(ammo, Math.Min(stock.Capacity(ammo), 12));
            }

            if (minute % 60 != 5 || !ConvoySystem.IsUnlocked(g.Context, fleet)) return;
            ItemId spareParts = catalog.Items.Require(ItemKeys.SpareParts);
            var taken = new Dictionary<int, double>();
            double Free(ItemId id) => Math.Floor(stock.Get(id) - (taken.TryGetValue(id.Index, out double n) ? n : 0) + 1e-9);
            void Take(ItemId id, double amount) => taken[id.Index] = (taken.TryGetValue(id.Index, out double n) ? n : 0) + amount;
            foreach ((string callsign, int pallets, double parts) in new[] { ("TTE-01", 10, 20.0), ("BLD-01", 6, 20.0), ("LIG-01", 2, 10.0), ("LIG-02", 2, 10.0) })
            {
                FleetUnit unit = fleet.Find(callsign);
                if (unit == null || !unit.Ready) continue;
                ItemId plt = Fullest(catalog, stock, taken);
                double load = Math.Max(0, Math.Min(pallets, Free(plt)));
                double spares = Math.Max(0, Math.Min(parts, Free(spareParts)));
                Take(plt, load);
                Take(spareParts, spares);
                var cargo = new List<(string, double)>();
                if (load > 0) cargo.Add((catalog.Items[plt].Id, load));
                if (spares > 0) cargo.Add((ItemKeys.SpareParts, spares));
                if (cargo.Count == 0) continue;
                var cmd = new DispatchConvoyCommand(RiskSectors[o.Turn++ % RiskSectors.Length], new[] { unit.Serial }, cargo);
                g.Enqueue(cmd);
                o.Pending.Add((cmd, unit.Definition.Escort != null && unit.Armed));
            }
        }

        /// <summary>Calibre paletizado con más palés en Base Central.</summary>
        private static ItemId Fullest(GameCatalog catalog, Stockpile stock, Dictionary<int, double> taken)
        {
            ItemId best = catalog.Items.Require(ItemKeys.Pallet762);
            double most = double.MinValue;
            foreach (string key in new[] { ItemKeys.Pallet762, ItemKeys.Pallet9, ItemKeys.Pallet556, ItemKeys.Pallet127 })
            {
                ItemId id = catalog.Items.Require(key);
                double free = stock.Get(id) - (taken.TryGetValue(id.Index, out double n) ? n : 0);
                if (free > most + 1e-9)
                {
                    most = free;
                    best = id;
                }
            }

            return best;
        }
    }
}
