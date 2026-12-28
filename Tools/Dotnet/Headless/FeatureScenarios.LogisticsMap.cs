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
using Retaguardia.Logistics.Air;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Map;
using Retaguardia.Logistics.Orders;
using Retaguardia.Logistics.Radio;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int MapDays = 5;
        private const int MapCutMinute = 3 * 1440 + 12 * 60;
        private const int MapSampleMinutes = 5;

        /// <summary>
        /// 0.0.36: plano de operaciones en flujo real. Cinco días de sostenimiento por órdenes
        /// permanentes a todos los puestos (dotación más una cisterna), helicóptero de carga
        /// con puente aéreo a puestos aislados, amenaza en ruta ×2 y fuego antiaéreo ×3; a las 84 h el
        /// mando corta las rutas de PN y ZI y lanza un vuelo a PN cada 4 h. El plano se refresca cada 5 min: cada convoy en marcha
        /// debe estar sobre su tramo, cada vuelo sobre su recta y cada incidencia nueva sobre su ruta o
        /// su nodo. Comprueba los totales por clase frente a los contadores de la simulación, la ficha
        /// de cada puesto y ruta, que el plano no altera la partida (columna de control sin plano), la
        /// gemela guardada con un convoy en ruta y el coste del refresco.
        /// </summary>
        private static void LogisticsMap(Report report, ulong seed)
        {
            var threat = new[]
            {
                new StatModifier(StatKeys.LogisticsRisk, ModifierKind.Multiply, 2),
                new StatModifier(StatKeys.AirThreat, ModifierKind.Multiply, 3),
            };
            GameManager map = Program.CreateGame(seed);
            map.Start();
            GameManager control = Program.CreateGame(seed);
            control.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            foreach (GameManager g in new[] { map, control, twin })
            {
                g.Context.Modifiers.SetSource("scenario.threat", threat);
                g.Step(1);
            }

            int tps = map.Config.TicksPerSecond;
            var model = new LogisticsMapModel();
            int samples = 0, convoyChecks = 0, sortieChecks = 0, markFaults = 0, trafficFaults = 0, maxConvoys = 0, maxSorties = 0, maxIncidents = 0, fogged = 0;
            double worstConvoy = 0, worstSortie = 0, worstIncident = 0;
            int incidentChecks = 0, incidentFaults = 0, lastChecked = 0;
            var seenKinds = new HashSet<MapIncidentKind>();
            double refreshMs = 0;
            long refreshBytes = 0;
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;

            for (int minute = 1; minute <= MapDays * 1440; minute++)
            {
                foreach (GameManager g in new[] { map, control, twin }) MapActionsOf(g, minute);
                map.Step(tps);
                control.Step(tps);
                twin.Step(tps);
                if (minute % MapSampleMinutes != 0) continue;

                long before = GC.GetAllocatedBytesForCurrentThread();
                var watch = System.Diagnostics.Stopwatch.StartNew();
                model.Refresh(map);
                watch.Stop();
                refreshMs += watch.Elapsed.TotalMilliseconds;
                refreshBytes += GC.GetAllocatedBytesForCurrentThread() - before;
                samples++;

                ConvoyState convoys = map.Context.Services.Get<ConvoyState>();
                AirliftState air = map.Context.Services.Get<AirliftState>();
                RouteNetworkState network = map.Context.Services.Get<RouteNetworkState>();
                MapIncidentLog log = map.Context.Services.Get<MapIncidentLog>();
                TransitRadioState radio;
                map.Context.Services.TryGet(out radio);
                if (model.Convoys.Count != convoys.Convoys.Count || model.Sorties.Count != air.Sorties.Count) markFaults++;
                maxConvoys = Math.Max(maxConvoys, convoys.Convoys.Count);
                maxSorties = Math.Max(maxSorties, air.Sorties.Count);
                int onLegs = 0;
                for (int i = 0; i < convoys.Convoys.Count; i++)
                {
                    Convoy c = convoys.Convoys[i];
                    MapPoint p = MapGeometry.Of(c);
                    // Niebla de guerra (0.0.39): sin enlace con la red de tránsito, la marca va a la última posición conocida.
                    TransitTrack track = radio != null && Logistics.Radio.TransitRadio.IsUnlocked(map.Context) ? radio.ConvoyTrack(c.Number) : null;
                    bool lost = track != null && track.Contact == TransitContact.Lost;
                    MapPoint shown = lost && track.KnownPosition ? new MapPoint(track.KnownX, track.KnownY) : p;
                    if (lost) fogged++;
                    if (i < model.Convoys.Count && (model.Convoys[i].Lost != lost || Math.Abs(model.Convoys[i].X - model.NX(shown)) > 1e-12
                        || Math.Abs(model.Convoys[i].Y - model.NY(shown)) > 1e-12)) markFaults++;
                    if (c.Leg != null) onLegs++;
                    if (!c.Moving || c.Leg == null || c.Phase == ConvoyPhase.Loading || c.Phase == ConvoyPhase.Unloading) continue;
                    RouteDefinition leg = c.Leg.Definition;
                    double d = p.DistanceToSegment(MapGeometry.Of(leg.From), MapGeometry.Of(leg.To));
                    worstConvoy = Math.Max(worstConvoy, d);
                    convoyChecks++;
                }

                if (model.Edges.Sum(e => e.Traffic) != onLegs) trafficFaults++;
                MapPoint home = MapGeometry.Of(network.Base);
                foreach (AirSortie s in air.Sorties)
                {
                    double d = MapGeometry.Of(s, network.Base).DistanceToSegment(home, MapGeometry.Of(s.Target));
                    worstSortie = Math.Max(worstSortie, d);
                    sortieChecks++;
                }

                foreach (MapNodeMark n in model.Nodes) if (n.X < 0 || n.X > 1 || n.Y < 0 || n.Y > 1) markFaults++;
                foreach (MapConvoyMark m in model.Convoys) if (m.X < 0 || m.X > 1 || m.Y < 0 || m.Y > 1) markFaults++;
                foreach (MapIncidentMark m in model.Incidents) if (m.Age < 0 || m.Age > 1) markFaults++;
                maxIncidents = Math.Max(maxIncidents, model.Incidents.Count);

                foreach (MapIncident inc in log.Incidents)
                {
                    if (inc.Number <= lastChecked) continue;
                    lastChecked = inc.Number;
                    incidentChecks++;
                    seenKinds.Add(inc.Kind);
                    double d;
                    if (inc.EdgeId.Length > 0)
                    {
                        RouteDefinition r = network.Edge(inc.EdgeId).Definition;
                        d = inc.Point.DistanceToSegment(MapGeometry.Of(r.From), MapGeometry.Of(r.To));
                    }
                    else if (inc.NodeId.Length > 0)
                    {
                        d = inc.Point.DistanceTo(MapGeometry.Of(map.Context.Services.Get<GameCatalog>().RouteNodes.Require(inc.NodeId)));
                    }
                    else
                    {
                        // Repetidor caído (0.0.39): sin nodo ni tramo, en el emplazamiento del repetidor.
                        d = double.PositiveInfinity;
                        foreach (RadioSiteDefinition site in map.Context.Services.Get<GameCatalog>().RadioSites) d = Math.Min(d, inc.Point.DistanceTo(Retaguardia.Logistics.Radio.TransitRadio.PointOf(site)));
                    }

                    worstIncident = Math.Max(worstIncident, d);
                    if (d > 1e-9 || inc.Text.Length == 0) incidentFaults++;
                }

                if (!reloaded && minute >= 3 * 1440)
                {
                    ConvoyState tc = twin.Context.Services.Get<ConvoyState>();
                    Convoy onRoad = tc.Convoys.FirstOrDefault(c => (c.Phase == ConvoyPhase.Outbound || c.Phase == ConvoyPhase.Return) && c.Moving && c.Leg != null && c.LegKm > 0.5);
                    if (onRoad != null || minute >= (MapDays - 1) * 1440 + 600)
                    {
                        reloaded = true;
                        reloadMinute = minute;
                        reloadState = onRoad != null ? onRoad.Label + " EN " + onRoad.Leg.Definition.Name + " A " + RouteNetworkSystem.Km(onRoad.LegKm) + " DE " + onRoad.At.Callsign : "SIN CONVOY EN RUTA";
                        MapIncidentLog tl = twin.Context.Services.Get<MapIncidentLog>();
                        var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                        saves.Save(twin, SaveReason.Manual);
                        // La amenaza del escenario no es estado de partida: se reaplica al construir la gemela, antes de restaurar.
                        LoadOutcome load = saves.Load(cfg =>
                        {
                            GameManager fresh = Program.CreateGameUnstarted(cfg);
                            fresh.Context.Modifiers.SetSource("scenario.threat", threat);
                            return fresh;
                        }, twin.Config);
                        MapIncidentLog restored = load.Game != null ? load.Game.Context.Services.Get<MapIncidentLog>() : null;
                        reloadMatches = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0 && load.Game.ComputeStateHash() == twin.ComputeStateHash()
                            && onRoad != null && restored != null && restored.Incidents.Count == tl.Incidents.Count && restored.TotalAll == tl.TotalAll
                            && MapGeometry.Of(load.Game.Context.Services.Get<ConvoyState>().Find(onRoad.Number)).Equals(MapGeometry.Of(onRoad));
                        twin.Dispose();
                        twin = load.Game;
                    }
                }
            }

            model.Refresh(map);
            ConvoyState cs = map.Context.Services.Get<ConvoyState>();
            AirliftState az = map.Context.Services.Get<AirliftState>();
            RouteNetworkState net = map.Context.Services.Get<RouteNetworkState>();
            MapIncidentLog ml = map.Context.Services.Get<MapIncidentLog>();
            GameCatalog catalog = map.Context.Services.Get<GameCatalog>();
            Line("PLANO REFRESCADO " + samples + " VECES · " + convoyChecks + " POSICIONES DE CONVOY EN MARCHA (DESVÍO MÁXIMO " + worstConvoy.ToString("0.###E+0", CultureInfo.InvariantCulture)
                + " KM) · " + sortieChecks + " POSICIONES DE VUELO (DESVÍO MÁXIMO " + worstSortie.ToString("0.###E+0", CultureInfo.InvariantCulture) + " KM)");
            Line("SIMULTÁNEOS: HASTA " + maxConvoys + " CONVOYES, " + maxSorties + " VUELOS Y " + maxIncidents + " INCIDENCIAS EN EL PLANO · FALLOS DE MARCA " + markFaults + " · FALLOS DE TRÁFICO " + trafficFaults
                + " · " + fogged + " MARCAS DE CONVOY SIN ENLACE EN SU ÚLTIMA POSICIÓN CONOCIDA");
            var kinds = (MapIncidentKind[])Enum.GetValues(typeof(MapIncidentKind));
            Line("INCIDENCIAS SITUADAS " + ml.TotalAll + ": " + string.Join(" · ", kinds.Where(k => ml.Total(k) > 0).Select(k => MapIncidents.Label(k) + " " + ml.Total(k)))
                + " · " + incidentChecks + " COMPROBADAS SOBRE SU RUTA O SU NODO (DESVÍO MÁXIMO " + worstIncident.ToString("0.###E+0", CultureInfo.InvariantCulture) + " KM)");
            Line("SIMULACIÓN: EMBOSCADAS " + cs.TotalAmbushes + " · AVERÍAS " + cs.TotalBreakdowns + " · AVISTAMIENTOS " + net.TotalSightings + " · BLOQUEOS " + net.TotalBlocks
                + " · FIRMES DAÑADOS " + net.TotalDamage + " · IMPACTOS ANTIAÉREOS " + az.TotalHits + " (" + az.TotalLost + " DERRIBOS) · VUELOS " + az.TotalSorties);
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);
            Line(model.StatusText);
            Line(model.ClockText + " · ESCALA " + model.ScaleText + " = " + F(Math.Round(model.ScaleFraction * 100, 1)) + " % DEL ANCHO · PROPORCIÓN " + F(Math.Round(model.Aspect, 3)));
            foreach (MapNodeMark n in model.Nodes.Where(n => n.HasRing || n.Isolated)) Line("  " + n.Label + " · " + BandLabel(n.Band) + (n.Inbound > 0 ? " · " + n.Inbound + " EN CAMINO" : string.Empty));
            Line(model.IncidentsText);
            foreach (MapIncidentMark r in model.IncidentRows.Take(5)) Line("  " + r.Title + ": " + r.Text);

            int fichaFaults = 0;
            string pnFicha = string.Empty;
            foreach (MapNodeMark n in model.Nodes.ToList())
            {
                model.Select(MapSelectionKind.Node, n.Id);
                model.Refresh(map);
                if (model.SelectionKind != MapSelectionKind.Node || !model.SelectionTitle.Contains("(" + n.Callsign + ")")) fichaFaults++;
                if (n.Kind == RouteNodeKind.Outpost)
                {
                    if (!model.HasSectorActions || !model.SelectionLines.Any(l => l.StartsWith("AUTONOMÍA ", StringComparison.Ordinal))) fichaFaults++;
                    if (n.Isolated && !model.SelectionLines.Any(l => l.StartsWith("SIN RUTA TERRESTRE", StringComparison.Ordinal))) fichaFaults++;
                    if (n.Callsign == "PN") pnFicha = model.SelectionTitle + ": " + string.Join(" | ", model.SelectionLines);
                }
            }

            foreach (MapEdgeMark e in model.Edges.ToList())
            {
                model.Select(MapSelectionKind.Edge, e.Id);
                model.Refresh(map);
                RouteEdgeState edge = net.Edge(e.Id);
                bool closed = edge.Closed;
                if (!edge.Opened)
                {
                    // Vía secundaria sin abrir (0.0.37): sin acciones de tráfico, con su obra de apertura.
                    if (model.HasRouteActions || !e.Unopened || !model.SelectionLines.Any(l => l.StartsWith("VÍA SECUNDARIA SIN ABRIR", StringComparison.Ordinal))) fichaFaults++;
                    continue;
                }

                if (!model.HasRouteActions || model.CloseText != (closed ? "REABRIR RUTA" : "CERRAR RUTA")) fichaFaults++;
            }

            foreach (Convoy c in cs.Convoys)
            {
                model.Select(MapSelectionKind.Convoy, LogisticsMapModel.Id(c.Number));
                model.Refresh(map);
                if (model.SelectionKind != MapSelectionKind.Convoy || model.SelectionLines.Count < 3) fichaFaults++;
            }

            foreach (MapIncidentMark m in model.IncidentRows.ToList())
            {
                model.Select(MapSelectionKind.Incident, LogisticsMapModel.Id(m.Number));
                model.Refresh(map);
                if (model.SelectionKind != MapSelectionKind.Incident || model.SelectionLines.Count == 0 || model.SelectionLines[0] != m.Text) fichaFaults++;
            }

            model.ClearSelection();
            model.Refresh(map);
            Line("FICHA DE PN: " + pnFicha);
            Line("FICHAS COMPROBADAS: " + model.Nodes.Count + " NODOS · " + model.Edges.Count + " RUTAS · " + cs.Convoys.Count + " CONVOYES · " + model.IncidentRows.Count + " INCIDENCIAS · FALLOS " + fichaFaults);

            bool totals = ml.Total(MapIncidentKind.Ambush) == cs.TotalAmbushes && ml.Total(MapIncidentKind.Breakdown) == cs.TotalBreakdowns
                && ml.Total(MapIncidentKind.Block) == net.TotalBlocks && ml.Total(MapIncidentKind.Damage) == net.TotalDamage
                && ml.Total(MapIncidentKind.Sighting) == net.TotalSightings - cs.TotalAmbushes
                && ml.Total(MapIncidentKind.AirHit) + ml.Total(MapIncidentKind.Shootdown) == az.TotalHits && ml.Total(MapIncidentKind.Shootdown) == az.TotalLost
                && kinds.Sum(k => ml.Total(k)) == ml.TotalAll && Math.Abs(map.Context.Counters.Get(LogisticsCounters.MapIncidents) - ml.TotalAll) < 1e-9;
            report.Check("PLANO: cada convoy en marcha sobre su tramo y cada vuelo sobre su recta en todo el flujo; marcas y tráfico conformes",
                samples == MapDays * 1440 / MapSampleMinutes + 0 && convoyChecks > 500 && sortieChecks >= 5 && worstConvoy < 1e-9 && worstSortie < 1e-9 && markFaults == 0 && trafficFaults == 0
                && maxConvoys >= 3);
            report.Check("INCIDENCIAS: totales por clase iguales a los contadores de la simulación (emboscadas, averías, avistamientos, bloqueos, firmes, fuego antiaéreo)",
                totals && ml.TotalAll >= 20 && cs.TotalAmbushes > 0 && cs.TotalBreakdowns > 0 && net.TotalSightings > cs.TotalAmbushes);
            report.Check("INCIDENCIAS: cada una situada sobre su ruta o su nodo; los cortes de PN y ZI se marcan como puestos aislados; 24 h y 64 como mucho en el plano",
                incidentFaults == 0 && incidentChecks == ml.TotalAll && ml.Total(MapIncidentKind.Isolated) >= 2
                && ml.Incidents.Count <= MapIncidentLog.MaxIncidents && model.Incidents.All(m => m.Age <= 1) && model.IncidentRows.Count <= LogisticsMapModel.MaxRows
                && model.IncidentRows.Select(r => r.Number).SequenceEqual(model.IncidentRows.Select(r => r.Number).OrderByDescending(n => n))
                && seenKinds.Contains(MapIncidentKind.Ambush) && seenKinds.Contains(MapIncidentKind.Isolated));
            report.Check("PLANO: ficha de cada nodo, ruta, convoy e incidencia con sus órdenes; PN y ZI aislados en la situación",
                fichaFaults == 0 && model.Nodes.Count(n => n.Isolated) >= 2 && model.StatusText.Contains("PUESTOS AISLADOS") && model.Alert
                && model.Edges.Count(e => e.Closed) == AirCutRoutes.Length);
            report.Check("PLANO: el refresco no altera la partida (misma huella que la columna de control sin plano)",
                map.ComputeStateHash() == control.ComputeStateHash());
            report.Check("PLANO: gemela guardada con un convoy en ruta, idéntica hasta el final y con el mismo plano",
                reloadMatches && twin.ComputeStateHash() == map.ComputeStateHash() && TwinPlan(twin, model));

            double usPerRefresh = refreshMs * 1000.0 / Math.Max(1, samples);
            double bytesPerRefresh = (double)refreshBytes / Math.Max(1, samples);
            long measured = tps * 1440L;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var sim = System.Diagnostics.Stopwatch.StartNew();
            map.Step(measured);
            sim.Stop();
            double usPerTick = sim.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE (24 H MEDIDAS): REFRESCO DEL PLANO " + usPerRefresh.ToString("0", CultureInfo.InvariantCulture) + " µS Y " + F(Math.Round(bytesPerRefresh / 1024, 1)) + " KB · SIMULACIÓN "
                + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO");
            report.Check("PLANO: coste acotado (refresco < 3 ms; simulación < 60 µs y < 96 B por ciclo)", usPerRefresh < 3000 && usPerTick < 60 && bytesPerTick < 96);
            map.Dispose();
            control.Dispose();
            twin.Dispose();
        }

        private static string BandLabel(MapBand band)
        {
            switch (band)
            {
                case MapBand.Critical: return "RESERVA CRÍTICA";
                case MapBand.Low: return "BAJO MÍNIMOS";
                case MapBand.Ok: return "SOSTENIDO";
                default: return "SIN ANILLO";
            }
        }

        /// <summary>El plano de la gemela coincide con el de la partida principal.</summary>
        private static bool TwinPlan(GameManager twin, LogisticsMapModel reference)
        {
            var copy = new LogisticsMapModel();
            copy.Refresh(twin);
            return copy.StatusText == reference.StatusText && copy.IncidentsText == reference.IncidentsText
                && copy.IncidentRows.Select(r => r.Title + r.Text).SequenceEqual(reference.IncidentRows.Select(r => r.Title + r.Text))
                && copy.Convoys.Count == reference.Convoys.Count && copy.Convoys.Zip(reference.Convoys, (a, b) => a.X == b.X && a.Y == b.Y).All(x => x);
        }

        /// <summary>
        /// Minuto 1: centro de rutas, línea de gasóleo, órdenes permanentes, puente aéreo y material del
        /// Alto Mando. Minuto 2: una cisterna (16 h de nave) y, tras ella, el helicóptero (72 h);
        /// política de puestos aislados.
        /// Minuto 3: palés y gasóleo a cada puesto. Cada 3 h, el Alto Mando repone palés, repuestos,
        /// chatarra y gasóleo. A las 84 h, el mando corta las rutas de PN y ZI; desde entonces, un vuelo con
        /// aterrizaje a PN cada 4 h (rechazado si el helicóptero no está disponible).
        /// </summary>
        private static void MapActionsOf(GameManager g, int minute)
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
                unlocks.GrantSilently(AirliftState.Unlock);
                foreach ((string key, double amount) in new[] { (ItemKeys.Scrap, 9000.0), (ItemKeys.SpareParts, 600.0), (ItemKeys.Fuel, 6000.0) })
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
                g.Enqueue(new OrderVehicleCommand("veh.helo"));
                g.Enqueue(new SetAirPolicyCommand(AirPolicy.Isolated));
                return;
            }

            if (minute == 3)
            {
                foreach (SectorDefinition sector in catalog.Sectors)
                {
                    g.Enqueue(new CreateRouteOrderCommand(string.Empty, sector.Id, ConvoyKind.Pallets));
                    g.Enqueue(new CreateRouteOrderCommand(string.Empty, sector.Id, ConvoyKind.Fuel));
                }

                return;
            }

            if (minute == MapCutMinute)
            {
                foreach (string route in AirCutRoutes) g.Enqueue(new SetRouteClosedCommand(route, true));
                // El corte llega tras un combate que vacía los depósitos de PN y ZI hasta un día de consumo:
                // con las órdenes de ruta al gasto de combate (0.0.45) estaban cubiertos y el puente no volaría.
                Retaguardia.Logistics.Outposts.OutpostState outposts = g.Context.Services.Get<Retaguardia.Logistics.Outposts.OutpostState>();
                double factor = Retaguardia.Logistics.Outposts.OutpostSystem.Factor(g.Context);
                foreach (string id in AirIsolated)
                {
                    Retaguardia.Logistics.Outposts.Outpost o = outposts.Of(catalog.Sectors.Require(id));
                    foreach (Retaguardia.Logistics.Outposts.OutpostUpkeepLine line in o.Lines)
                        o.Stock.SetAmount(line.Item, Math.Min(o.Stock.Get(line.Item), Math.Floor(o.RateOf(line, factor))));
                }
            }

            if (minute > MapCutMinute && (minute - MapCutMinute) % 240 == 20) g.Enqueue(new LaunchAirliftCommand("sec.north_bridge", AirMode.Land));

            if (minute % 180 == 4)
            {
                string[] keys =
                {
                    ItemKeys.Pallet762, ItemKeys.Pallet9, ItemKeys.Pallet556, ItemKeys.Pallet127, ItemKeys.PalletAT, ItemKeys.PalletMortar, ItemKeys.SpareParts, ItemKeys.Scrap,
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
