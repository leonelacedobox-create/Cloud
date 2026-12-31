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
using Retaguardia.Logistics.Radio;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int TransitDays = 4;

        /// <summary>Lo que la campaña reforzada recibe del Alto Mando para la red y lo que ha ordenado.</summary>
        private sealed class TransitLedger
        {
            public double Scrap;
            public double Parts;
            public double Fuel;
            public readonly List<string> Orders = new List<string>();
            public readonly List<int> OrderedAt = new List<int>();
            public bool CadenceSet;
            public long LostUnitMinutes;
            public long TransitUnitMinutes;
            public int MaxQueue;
            public int MaxLost;
        }

        /// <summary>
        /// 0.0.39: red de radio de tránsito en flujo real. Tres campañas de cuatro días con la misma
        /// semilla, amenaza ×2, la misma flota y el mismo sostenimiento por doce órdenes permanentes
        /// (como en 0.0.38). La red se autoriza sola tras los tres primeros convoyes completados. La
        /// columna BÁSICA se queda con las diez estaciones fijas, un operador y parte cada 30 min. La
        /// columna REFORZADA instala los tres repetidores de campaña, dos turnos de operadores,
        /// equipos de largo alcance y una sección de transmisiones adicional (material del Alto
        /// Mando) y pasa a parte cada 15 min. Compara cobertura, tiempo sin enlace, partes
        /// diferidos, latencia, alarmas por falta de noticias y avisos de amenaza; comprueba
        /// contadores, panel, plano con niebla de guerra, la gemela guardada con un convoy sin enlace
        /// y el coste por ciclo.
        /// </summary>
        private static void TransitRadio(Report report, ulong seed)
        {
            GameManager basic = Program.CreateGame(seed);
            basic.Start();
            GameManager strong = Program.CreateGame(seed);
            strong.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            // Amenaza logística ×2 y frente de alta intensidad (0.0.87: consumo de rutina de los puestos ×5, el tráfico de convoyes
            // hacia los puestos lejanos para el que se diseñó el banco antes de recalibrar la asignación de rutina al fuego medido).
            var threat = new[] { new StatModifier(StatKeys.LogisticsRisk, ModifierKind.Percent, 1.0), new StatModifier(StatKeys.OutpostUpkeep, ModifierKind.Multiply, 5) };
            foreach (GameManager g in new[] { basic, strong, twin })
            {
                g.Context.Modifiers.SetSource("scenario.threat", threat);
                g.Step(1);
            }

            // La gemela sigue a la red básica: es la que pierde el enlace en los huecos de cobertura.
            var reinforced = new Dictionary<GameManager, bool> { [basic] = false, [strong] = true, [twin] = false };
            var ledgers = new Dictionary<GameManager, TransitLedger> { [basic] = new TransitLedger(), [strong] = new TransitLedger(), [twin] = new TransitLedger() };
            int tps = strong.Config.TicksPerSecond;
            int unlockMinute = -1;
            double convoysAtUnlock = 0;
            double coverageAtUnlock = 0;
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;

            for (int minute = 1; minute <= TransitDays * 1440; minute++)
            {
                foreach (GameManager g in new[] { basic, strong, twin }) TransitActionsOf(g, minute, reinforced[g], ledgers[g]);
                basic.Step(tps);
                strong.Step(tps);
                twin.Step(tps);
                foreach (GameManager g in new[] { basic, strong })
                {
                    TransitRadioState r = g.Context.Services.Get<TransitRadioState>();
                    TransitLedger l = ledgers[g];
                    l.LostUnitMinutes += r.LostCount;
                    l.TransitUnitMinutes += r.InTransit;
                    l.MaxQueue = Math.Max(l.MaxQueue, r.Queue.Count);
                    l.MaxLost = Math.Max(l.MaxLost, r.LostCount);
                }

                if (unlockMinute < 0 && Logistics.Radio.TransitRadio.IsUnlocked(basic.Context))
                {
                    unlockMinute = minute;
                    convoysAtUnlock = basic.Context.Counters.Get(LogisticsCounters.ConvoysCompleted);
                }

                if (unlockMinute > 0 && minute == unlockMinute + 2) coverageAtUnlock = basic.Context.Services.Get<TransitRadioState>().Coverage;

                if (!reloaded && minute >= 1440 + 360)
                {
                    TransitRadioState tr = twin.Context.Services.Get<TransitRadioState>();
                    TransitTrack lost = tr.Tracks.FirstOrDefault(t => t.Contact == TransitContact.Lost && t.Pending.Count > 0);
                    if (lost != null || minute >= (TransitDays - 1) * 1440)
                    {
                        reloaded = true;
                        reloadMinute = minute;
                        reloadState = lost != null
                            ? lost.Callsign + " SIN ENLACE DESDE EL MIN " + lost.LostSince + " CON " + lost.Pending.Count + " PARTES RETENIDOS · " + tr.Queue.Count + " EN COLA · "
                              + tr.TotalReports + " PARTES CURSADOS"
                            : "SIN UNIDADES SIN ENLACE";
                        var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                        saves.Save(twin, SaveReason.Manual);
                        LoadOutcome load = saves.Load(cfg =>
                        {
                            GameManager fresh = Program.CreateGameUnstarted(cfg);
                            fresh.Context.Modifiers.SetSource("scenario.threat", threat);
                            return fresh;
                        }, twin.Config);
                        TransitRadioState restored = load.Game != null ? load.Game.Context.Services.Get<TransitRadioState>() : null;
                        bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                        bool sameHash = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                        TransitTrack again = lost != null && restored != null ? restored.Track(lost.Key) : null;
                        bool sameTrack = again != null && again.Contact == TransitContact.Lost && again.Pending.Count == lost.Pending.Count && again.KnownMinute == lost.KnownMinute
                            && restored.Queue.Count == tr.Queue.Count;
                        reloadMatches = loaded && sameHash && sameTrack;
                        if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA") + (sameTrack ? string.Empty : " · SEGUIMIENTO DISTINTO");
                        TransitLedger twinLedger = ledgers[twin];
                        twin.Dispose();
                        twin = load.Game;
                        reinforced[twin] = false;
                        ledgers[twin] = twinLedger;
                    }
                }
            }

            TransitRadioState rb = basic.Context.Services.Get<TransitRadioState>();
            TransitRadioState rs = strong.Context.Services.Get<TransitRadioState>();
            TransitLedger lb = ledgers[basic];
            TransitLedger ls = ledgers[strong];
            ConvoyState cb = basic.Context.Services.Get<ConvoyState>();
            ConvoyState cs = strong.Context.Services.Get<ConvoyState>();
            OrderSummary sb = Summarize(basic);
            OrderSummary ss = Summarize(strong);
            double lostB = lb.TransitUnitMinutes > 0 ? lb.LostUnitMinutes / (double)lb.TransitUnitMinutes : 0;
            double lostS = ls.TransitUnitMinutes > 0 ? ls.LostUnitMinutes / (double)ls.TransitUnitMinutes : 0;
            double deferB = rb.TotalReports > 0 ? rb.TotalDeferred / (double)rb.TotalReports : 0;
            double deferS = rs.TotalReports > 0 ? rs.TotalDeferred / (double)rs.TotalReports : 0;

            Line("RED DE TRÁNSITO AUTORIZADA EN EL MIN " + unlockMinute + " (TRAS " + F(convoysAtUnlock) + " CONVOYES COMPLETADOS) · COBERTURA INICIAL "
                + Logistics.Radio.TransitRadio.Percent(coverageAtUnlock));
            foreach (var pair in new[] { ("BÁSICA", basic, rb, lb, lostB, deferB), ("REFORZADA", strong, rs, ls, lostS, deferS) })
            {
                TransitRadioState r = pair.Item3;
                Line(pair.Item1 + ": COBERTURA " + Logistics.Radio.TransitRadio.Percent(r.Coverage) + " · " + r.RelaysInstalled + " REPETIDORES · OPERADORES "
                    + Logistics.Radio.TransitRadio.Operators(pair.Item2.Context) + " · CADENCIA " + r.Cadence + " MIN · " + r.TotalReports + " PARTES (" + r.TotalDeferred + " DIFERIDOS, "
                    + Logistics.Radio.TransitRadio.Percent(pair.Item6) + ") · LATENCIA MEDIA " + r.MeanLatency.ToString("0.00", CultureInfo.InvariantCulture) + " MIN · SIN ENLACE "
                    + Logistics.Radio.TransitRadio.Percent(pair.Item5) + " DEL TIEMPO EN RUTA · " + r.TotalNoNews + " ALARMAS SIN NOTICIAS · " + r.TotalWarnings + " AVISOS DE AMENAZA · "
                    + r.TotalRequests + " PETICIONES · " + r.TotalDropped + " DESCARTADOS · COLA MÁX " + pair.Item4.MaxQueue + " · " + r.TotalOutages + " CAÍDAS");
            }

            Line("MATERIAL DEL ALTO MANDO PARA LA RED REFORZADA: CHATARRA " + F(Math.Round(ls.Scrap)) + " · REPUESTOS " + F(Math.Round(ls.Parts)) + " · GASÓLEO " + F(Math.Round(ls.Fuel))
                + " L · ÓRDENES: " + string.Join(", ", ls.Orders.Select((o, i) => o + " (MIN " + ls.OrderedAt[i] + ")")));
            Line("EMBOSCADAS: BÁSICA " + cb.TotalAmbushes + " · REFORZADA " + cs.TotalAmbushes + " · ENTREGADO: BÁSICA "
                + F(Math.Round(basic.Context.Counters.Get(LogisticsCounters.DeliveredKg) / 1000, 1)) + " T · REFORZADA " + F(Math.Round(strong.Context.Counters.Get(LogisticsCounters.DeliveredKg) / 1000, 1)) + " T");
            Line("SOSTENIMIENTO BÁSICA: " + sb.Text);
            Line("SOSTENIMIENTO REFORZADA: " + ss.Text);
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);

            var model = new TransitRadioModel();
            model.Refresh(basic);
            Line(model.StatusText);
            Line(model.NetText);
            Line(model.CoverageText);
            Line(model.GapsText);
            foreach (TransitUnitRow row in model.Units.Take(3)) Line("  " + row.Callsign + ": " + row.ContactText + " · " + row.LastText);
            foreach (TransitTrafficRow row in model.Traffic.Take(5)) Line("  " + row.Text);
            var strongModel = new TransitRadioModel();
            strongModel.Refresh(strong);
            foreach (TransitRelayRow row in strongModel.Relays) Line("  " + row.Name + ": " + row.StateText + " · " + row.GainText);
            Line(strongModel.SummaryText);
            foreach (string fragment in new[] { "RED DE RADIO DE TRÁNSITO EN SERVICIO", "REPETIDOR INSTALADO Y EN SERVICIO", "SIN NOTICIAS DE ", "RESTABLECIDO EL CONTACTO CON", "PARTE DE LA RED DE TRÁNSITO", "REPETIDOR FUERA DE SERVICIO" })
            {
                string msg = strong.Log.FindLatestContaining(fragment).Message ?? basic.Log.FindLatestContaining(fragment).Message;
                Line(msg ?? "SIN MENSAJE: " + fragment);
            }

            var map = new LogisticsMapModel();
            map.Refresh(basic);
            int lostConvoys = rb.Tracks.Count(t => t.Kind == TransitUnitKind.Convoy && t.Contact == TransitContact.Lost);
            int fogged = map.Convoys.Count(c => c.Lost);
            Line("PLANO (BÁSICA): " + map.Radio.Count + " EMPLAZAMIENTOS CON SU ALCANCE · " + map.Convoys.Count + (map.Convoys.Count == 1 ? " CONVOY, " : " CONVOYES, ") + fogged + " EN SU ÚLTIMA POSICIÓN CONOCIDA");

            MapIncidentLog logB = basic.Context.Services.Get<MapIncidentLog>();
            MapIncidentLog logS = strong.Context.Services.Get<MapIncidentLog>();
            report.Check("RED DE TRÁNSITO: se autoriza sola tras tres convoyes completados con huecos de cobertura en las rutas largas",
                unlockMinute > 0 && convoysAtUnlock >= 3 && rb.Announced && rs.Announced && coverageAtUnlock > 0.6 && coverageAtUnlock < 0.97);
            report.Check("RED DE TRÁNSITO: las unidades dan parte en flujo real (salida, paso, posición, llegada) y la red básica los difiere fuera de cobertura",
                rb.TotalReports >= 200 && rs.TotalReports >= 200 && rb.TotalDeferred > 0 && lostB > 0.03 && rb.TotalNoNews >= 0);
            report.Check("RED REFORZADA: tres repetidores en servicio, más cobertura, menos tiempo sin enlace y menos partes diferidos",
                rs.RelaysInstalled == 3 && rs.Coverage > rb.Coverage + 0.05 && lostS < lostB * 0.7 && deferS < deferB);
            report.Check("RED REFORZADA: más operadores con el doble de partes de posición y la latencia no empeora; la red básica no pierde partes por saturación",
                rs.TotalReports > rb.TotalReports && rs.MeanLatency <= rb.MeanLatency + 0.5 && rb.TotalDropped == 0 && ls.CadenceSet && rs.Cadence == 15);
            report.Check("RED DE TRÁNSITO: avisos de amenaza cursados a las unidades en contacto en las dos redes, uno por ruta y unidad",
                rb.TotalWarnings > 0 && rs.TotalWarnings > 0 && OneWarningPerLeg(rb) && OneWarningPerLeg(rs));
            report.Check("RED DE TRÁNSITO: contadores coherentes con el estado (partes, diferidos, avisos, alarmas, repetidores, caídas e incidencias del plano)",
                basic.Context.Counters.Get(LogisticsCounters.RadioReports) == rb.TotalReports && strong.Context.Counters.Get(LogisticsCounters.RadioReports) == rs.TotalReports
                && basic.Context.Counters.Get(LogisticsCounters.RadioDeferred) == rb.TotalDeferred && strong.Context.Counters.Get(LogisticsCounters.RadioWarnings) == rs.TotalWarnings
                && basic.Context.Counters.Get(LogisticsCounters.RadioNoNews) == rb.TotalNoNews && strong.Context.Counters.Get(LogisticsCounters.RadioRelays) == rs.TotalRelays
                && strong.Context.Counters.Get(LogisticsCounters.RadioOutages) == rs.TotalOutages && logS.Total(MapIncidentKind.RelayDown) == rs.TotalOutages
                && logB.Total(MapIncidentKind.NoNews) <= rb.TotalNoNews * 2);
            report.Check("RED DE TRÁNSITO: no resta entregas al sostenimiento (≥ 90 %, demanda desatendida no peor)",
                strong.Context.Counters.Get(LogisticsCounters.DeliveredKg) >= basic.Context.Counters.Get(LogisticsCounters.DeliveredKg) * 0.9 && ss.Unmet <= sb.Unmet * 1.05 + 1);
            report.Check("PANEL Y PLANO: panel con unidades, tráfico y repetidores; el plano dibuja el alcance y sitúa sin enlace en su última posición conocida",
                model.Visible && model.Units.Count == rb.Tracks.Count && model.Relays.Count == 3 && model.Traffic.Count == Math.Min(TransitRadioModel.TrafficLines, rb.Traffic.Count)
                && strongModel.Relays.All(r => r.Installed) && map.Radio.Count == rb.Sites.Count && fogged == lostConvoys
                && model.StatusText.StartsWith("RED DE TRÁNSITO: ", StringComparison.Ordinal));
            report.Check("RED DE TRÁNSITO: gemela guardada con un convoy sin enlace y partes retenidos, idéntica hasta el final",
                reloadMatches && basic.ComputeStateHash() == twin.ComputeStateHash());

            long measured = tps * 600L;
            var watchModel = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) new TransitRadioModel().Refresh(twin);

            watchModel.Stop();
            double msRefresh = watchModel.Elapsed.TotalMilliseconds / 20;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            twin.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON RED BÁSICA, 12 ÓRDENES PERMANENTES Y AMENAZA ×2: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO · REFRESCO COMPLETO DEL PANEL (COBERTURAS RECALCULADAS) "
                + msRefresh.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
            report.Check("RED DE TRÁNSITO: coste estable (< 60 µs y < 128 B por ciclo; refresco completo del panel < 25 ms)", usPerTick < 60 && bytesPerTick < 128 && msRefresh < 25);
            basic.Dispose();
            strong.Dispose();
            twin.Dispose();
        }

        /// <summary>
        /// Minuto 1: centro de rutas, línea de gasóleo, órdenes permanentes y material. Minuto 2: una
        /// cisterna y un camión. Minuto 3: palés y gasóleo de Base Central a cada puesto. Cada 3 h el
        /// Alto Mando repone el sostenimiento. La campaña reforzada, en cuanto se autoriza la red,
        /// recibe el material y ordena una mejora o un repetidor por minuto, y pasa a parte cada 15 min.
        /// </summary>
        private static void TransitActionsOf(GameManager g, int minute, bool reinforced, TransitLedger ledger)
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
                SalvageResupply(catalog, stock, fleet);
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

                return;
            }

            if (minute % 180 == 4) SalvageResupply(catalog, stock, fleet);
            if (!reinforced || !Logistics.Radio.TransitRadio.IsUnlocked(g.Context)) return;
            TransitRadioState radio = g.Context.Services.Get<TransitRadioState>();
            if (!ledger.CadenceSet)
            {
                g.Enqueue(new SetTransitCadenceCommand(15));
                ledger.CadenceSet = true;
                return;
            }

            UpgradeState upgrades = g.Context.Services.Get<UpgradeState>();
            string[] plan = { "upg.radio.operators", "upg.radio.operators", "upg.radio.sets", "upg.radio.signals", "rad.relay.salinas", "rad.relay.dunas", "rad.relay.vertedero" };
            int done = ledger.Orders.Count;
            if (done >= plan.Length) return;
            string next = plan[done];
            ItemBundle cost;
            if (next.StartsWith("upg.", StringComparison.Ordinal))
            {
                int wanted = plan.Take(done + 1).Count(p => p == next);
                if (upgrades.GetLevel(next) >= wanted) return;
                cost = upgrades.Evaluate(next, stock).Cost;
            }
            else
            {
                RadioSiteState site = radio.Site(next);
                if (site == null || site.Installed || site.Work != RelayWork.None) return;
                cost = site.Definition.Cost;
            }

            // Material del Alto Mando para la red: se repone lo que falte para esta orden.
            ItemId scrap = catalog.Items.Require(ItemKeys.Scrap);
            ItemId parts = catalog.Items.Require(ItemKeys.SpareParts);
            for (int i = 0; i < cost.Count; i++)
            {
                double missing = Math.Max(0, cost[i].Amount - stock.Get(cost[i].Item));
                if (missing <= 0) continue;
                stock.SetAmount(cost[i].Item, cost[i].Amount);
                if (cost[i].Item == scrap) ledger.Scrap += missing;
                else if (cost[i].Item == parts) ledger.Parts += missing;
                else if (cost[i].Item == fleet.FuelItem) ledger.Fuel += missing;
            }

            if (next.StartsWith("upg.", StringComparison.Ordinal)) g.Enqueue(new PurchaseUpgradeCommand(next));
            else g.Enqueue(new InstallRelayCommand(next));
            ledger.Orders.Add(next);
            ledger.OrderedAt.Add(minute);
        }

        /// <summary>
        /// Un aviso por ruta y unidad en cada red. Se agrupa dentro de cada partida: las dos redes despachan los mismos
        /// convoyes y pueden avisar al mismo convoy de la misma ruta en el mismo minuto (0.0.58).
        /// </summary>
        private static bool OneWarningPerLeg(TransitRadioState net) =>
            net.Traffic.Where(m => m.Outbound && m.Kind == TransitReportKind.Warning).GroupBy(m => m.Key + "|" + m.WarnEdge + "|" + m.Created).All(gr => gr.Count() == 1);
    }
}
