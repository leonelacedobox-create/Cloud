using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat.Endurance;
using Retaguardia.Combat.FireSupport;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Air;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int FmDays = 5;
        private const int FmOperatorMinutes = 60;

        /// <summary>Seguimiento de una columna del monitor del frente.</summary>
        private sealed class MonitorLedger
        {
            public readonly bool Operator;
            public readonly FrontMonitorPanel Panel;
            public readonly PerimeterModel Model = new PerimeterModel();
            public double Expected;
            public int Ordinary;
            public int HordeContacts;
            public int ContactsBefore;
            public object HordeRef;
            public int HordeBefore;
            public int PeakHours;
            public readonly int[] BandHours = new int[5];
            public int HordeSamples, HordeShown;
            public int Refreshes, ReadOnlyBreaks;
            public int CardsSound = -1;
            public string[] FirstCards;
            public EnduranceLevel Worst = EnduranceLevel.Sustained;
            public int DryMinutes;
            public int Presses, Sent;
            public readonly List<UrgentResupplyCommand> Orders = new List<UrgentResupplyCommand>();
            public readonly HashSet<int> Numbers = new HashSet<int>();
            public readonly HashSet<int> Delivered = new HashSet<int>();
            public int WrongTarget;
            public int OutsideAlert;
            public int FirstOrderAt = -1;
            public string FirstOrder = string.Empty;
            public string InboundCard = string.Empty;
            public string InboundRoad = string.Empty;
            public bool InboundSeen;
            public string TopUrgency = string.Empty;
            public string Header = string.Empty;

            public MonitorLedger(bool op)
            {
                Operator = op;
                Panel = Model.Monitor;
            }
        }

        /// <summary>
        /// 0.0.52: monitor del frente en flujo real. Tres campañas de 5 días con la misma semilla y la amenaza
        /// natural; ZI en explotación intensiva; convoyes simulados cada 6 h reponen todos los puestos menos la
        /// munición de ZI. En SIN MONITOR nadie lleva munición a ZI. En MONITOR un operador mira el monitor
        /// cada hora y pulsa CONVOYES URGENTES A LOS SECTORES EN ALERTA (convoyes reales con los palés de la
        /// base); su gemela se guarda y se carga con el primer convoy urgente en camino. Comprueba las
        /// tarjetas (estado, amenaza, barras por calibre, escuadras), que el refresco solo lee, la previsión de
        /// contactos por hora frente a los contactos reales, el escalón de horda, el orden por urgencia, el
        /// botón de convoyes urgentes y lo que va en camino, el parte, el puente aéreo urgente con lanzamiento
        /// en ZI, la gemela y el coste.
        /// </summary>
        private static void FrontMonitor(Report report, ulong seed)
        {
            GameManager control = Program.CreateGame(seed);
            GameManager monitor = Program.CreateGame(seed);
            GameManager twin = Program.CreateGame(seed);
            foreach (GameManager g in new[] { control, monitor, twin })
            {
                g.Start();
                g.Step(1);
            }

            var ledgers = new Dictionary<GameManager, MonitorLedger> { [control] = new MonitorLedger(false), [monitor] = new MonitorLedger(true), [twin] = new MonitorLedger(true) };
            int tps = monitor.Config.TicksPerSecond;
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;
            for (int minute = 1; minute <= FmDays * 1440; minute++)
            {
                foreach (GameManager g in new[] { control, monitor, twin })
                {
                    EnduranceActionsOf(g, minute, false);
                    if (g == control) AirReadiness(g, minute);
                    else if (minute % EnRefillMinutes == 0) BaseAmmo(g);
                }

                // El operador mira el monitor y pulsa el botón antes del minuto (las órdenes entran en el ciclo).
                foreach (GameManager g in new[] { monitor, twin }) MonitorOperator(g, minute, ledgers[g]);
                foreach (GameManager g in new[] { control, monitor }) Forecast(g, ledgers[g]);
                foreach (GameManager g in new[] { control, monitor, twin }) g.Step(tps);
                foreach (GameManager g in new[] { control, monitor }) ObserveMonitor(g, minute, ledgers[g]);
                if (minute % FmOperatorMinutes == 0) InspectMonitor(control, minute, ledgers[control]);

                // Gemela de MONITOR guardada y cargada con el primer convoy urgente en camino.
                MonitorLedger lm = ledgers[monitor];
                if (!reloaded && lm.FirstOrderAt > 0 && minute == lm.FirstOrderAt + 10)
                {
                    reloaded = true;
                    reloadMinute = minute;
                    ConvoyState ca = twin.Context.Services.Get<ConvoyState>();
                    reloadState = ca.Convoys.Count + " CONVOYES EN MARCHA · " + string.Join(", ", ca.Convoys.Select(c => c.Label + " " + c.Phase));
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                    bool sameHash = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    reloadMatches = loaded && sameHash && ca.Convoys.Count > 0;
                    if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA");
                    MonitorLedger lt = ledgers[twin];
                    ledgers.Remove(twin);
                    twin.Dispose();
                    twin = load.Game;
                    ledgers[twin] = lt;
                }
            }

            bool twinSame = reloaded && twin.ComputeStateHash() == monitor.ComputeStateHash();
            MonitorLedger lc = ledgers[control], lo = ledgers[monitor];
            EnduranceState ec = control.Context.Services.Get<EnduranceState>(), eo = monitor.Context.Services.Get<EnduranceState>();
            foreach (var row in new[] { ("SIN MONITOR", control, lc), ("MONITOR", monitor, lo) })
            {
                MonitorLedger l = row.Item3;
                EnduranceState s = row.Item2.Context.Services.Get<EnduranceState>();
                Line(row.Item1 + ": ZI PEOR NIVEL " + s.Label(l.Worst) + " · " + l.DryMinutes + " MIN-ESCUADRA SIN MUNICIÓN · CONTACTOS PREVISTOS "
                     + l.Expected.ToString("0.0", CultureInfo.InvariantCulture) + " · REALES (SIN HORDA) " + l.Ordinary + " · DE HORDA " + l.HordeContacts
                     + " · HORAS-SECTOR POR ESCALÓN " + string.Join(", ", Enumerable.Range(0, 5).Select(i => ((ThreatBand)i) + " " + l.BandHours[i])) + " · CON PICO " + l.PeakHours);
            }

            Line("MONITOR: " + lo.Presses + " PULSACIONES DEL BOTÓN · " + lo.Sent + " ÓRDENES · " + lo.Orders.Count(o => o.Result == ResupplyResult.Done) + " CONVOYES · "
                 + lo.Orders.Where(o => o.Result == ResupplyResult.Done).Sum(o => o.Pallets) + " PALÉS · " + lo.Delivered.Count + " ENTREGADOS · RESULTADOS "
                 + string.Join(", ", lo.Orders.GroupBy(o => o.Result).Select(gr => gr.Key + " " + gr.Count()))
                 + string.Concat(lo.Orders.Where(o => o.Result != ResupplyResult.Done).Select(o => " · " + o.SectorId + ": " + o.Detail)));
            Line("   PRIMERA ORDEN (" + ThreatWhen(lo.FirstOrderAt) + "): " + lo.FirstOrder);
            Line("   TARJETA ZI CON EL CONVOY EN CAMINO: " + lo.InboundCard + " · " + lo.InboundRoad);
            if (lo.FirstCards != null) foreach (string t in lo.FirstCards) Line("   " + t);
            Line("SIN MONITOR, FINAL: " + lc.Header + " · PRIMERA EN URGENCIA " + lc.TopUrgency);

            // Ejercicio de puente aéreo: con ZI sin munición, el botón PUENTE AÉREO de su tarjeta lanza en paracaídas.
            string airText;
            bool airOk = AirDrill(control, lc, out airText);
            Line("PUENTE AÉREO URGENTE (SIN MONITOR, FINAL): " + airText);
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);

            double ratioC = lc.Ordinary > 0 ? lc.Expected / lc.Ordinary : double.NaN;
            double ratioO = lo.Ordinary > 0 ? lo.Expected / lo.Ordinary : double.NaN;
            int urgentLogs = Count(monitor, "REABASTECIMIENTO URGENTE A ");
            LogEntry firstLog = monitor.Log.FindLatestContaining("REABASTECIMIENTO URGENTE A ZI: ");
            int done = lo.Orders.Count(o => o.Result == ResupplyResult.Done);
            report.Check("MONITOR: una tarjeta por sector en el orden del anillo, con estado, amenaza del catálogo, TRC, barras por calibre en uso y escuadras", lo.CardsSound == 1 && lc.CardsSound == 1);
            report.Check("MONITOR: el refresco del monitor solo lee (huella igual antes y después en cada inspección)", lo.Refreshes > 0 && lo.ReadOnlyBreaks == 0 && lc.ReadOnlyBreaks == 0);
            report.Check("AMENAZA: la previsión de contactos por hora coincide con los contactos reales sin horda (±20 % en cada campaña)",
                ratioC > 0.8 && ratioC < 1.2 && ratioO > 0.8 && ratioO < 1.2 && lc.Ordinary >= 60);
            report.Check("AMENAZA: el escalón cambia con la fase del día y la explotación (al menos tres escalones vistos) y marca HORDA mientras haya una anunciada sobre el sector",
                lc.BandHours.Count(h => h > 0) >= 3 && lc.HordeShown == lc.HordeSamples && lo.HordeShown == lo.HordeSamples);
            report.Check("URGENCIA: con ZI sin munición, el orden por urgencia pone ZI en cabeza", lc.TopUrgency.StartsWith("ZI ", StringComparison.Ordinal));
            // 0.0.87: con el respaldo de cajas sueltas también con muelle salen más convoyes urgentes; la única negativa admitida es la
            // del parque comprometido (sin vehículos listos), que el mando recibe con su motivo.
            report.Check("BOTÓN: el operador solo despacha a sectores con TRC BAJO o peor, con convoyes reales que llegan a su sector (negativa solo por parque comprometido)",
                done >= 2 && lo.OutsideAlert == 0 && lo.WrongTarget == 0 && lo.Delivered.Count >= done - 1
                && lo.Orders.All(o => o.Result == ResupplyResult.Done || (o.Result == ResupplyResult.Rejected && o.Detail.Contains("SIN VEHÍCULOS LISTOS"))));
            report.Check("BOTÓN: ZI no pasa de CRÍTICO y pasa menos tiempo sin munición que sin monitor, que llega a AGOTÁNDOSE",
                lo.Worst <= EnduranceLevel.Critical && lo.DryMinutes < lc.DryMinutes && lc.Worst == EnduranceLevel.Exhausted);
            report.Check("EN CAMINO: la tarjeta muestra el convoy y su llegada, y el convoy urgente deja de pedirse mientras cubre el plan",
                lo.InboundSeen && lo.InboundCard.StartsWith("EN CAMINO: EL CONVOY ", StringComparison.Ordinal) && lo.InboundRoad == "CONVOY URGENTE · CUBIERTO");
            report.Check("PARTE: cada orden urgente da un parte de prioridad en el canal de logística y cuenta en el contador",
                urgentLogs == done && firstLog.IsValid && firstLog.Precedence == Precedence.Priority && firstLog.Channel == LogChannel.Logistics
                && monitor.Context.Counters.Get(LogisticsCounters.UrgentConvoys) == done);
            report.Check("PUENTE AÉREO URGENTE: con ZI sin munición, lanzamiento en paracaídas de la munición que falta y el tiempo de combate de ZI se recupera", airOk);
            report.Check("MONITOR: gemela guardada con un convoy urgente en camino, idéntica hasta el final", reloadMatches && twinSame);

            const int measured = 3000;
            var watchModel = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++)
            {
                var m = new PerimeterModel();
                m.Refresh(monitor);
            }

            watchModel.Stop();
            double msRefresh = watchModel.Elapsed.TotalMilliseconds / 20;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            monitor.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON EL MONITOR: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture)
                 + " B/CICLO · REFRESCO DE LA PESTAÑA CON EL MONITOR " + msRefresh.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
            report.Check("MONITOR: coste estable (< 45 µs y < 128 B por ciclo; refresco de la pestaña con el monitor < 12 ms)", usPerTick < 45 && bytesPerTick < 128 && msRefresh < 12);
            control.Dispose();
            monitor.Dispose();
            twin.Dispose();
        }

        private static int Count(GameManager g, string fragment)
        {
            int n = 0;
            for (int i = 0; i < g.Log.Count; i++)
            {
                if (g.Log[i].Message.Contains(fragment)) n++;
            }

            return n;
        }

        /// <summary>Minuto 1: puente aéreo y lanzamientos autorizados; minuto 2: un helicóptero de carga en construcción.</summary>
        private static void AirReadiness(GameManager g, int minute)
        {
            if (minute == 1)
            {
                UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently(AirliftState.Unlock);
                unlocks.GrantSilently(AirliftState.DropUnlock);
                return;
            }

            if (minute != 2) return;
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            foreach ((string key, double amount) in new[] { (ItemKeys.Scrap, 6000.0), (ItemKeys.SpareParts, 450.0), (ItemKeys.Fuel, 6000.0) })
            {
                ItemId item = eco.Catalog.Require(key);
                if (eco.Base.Capacity(item) < amount) eco.Base.SetCapacity(item, amount);
                eco.Base.SetAmount(item, amount);
            }

            g.Enqueue(new OrderVehicleCommand("veh.helo"));
        }

        /// <summary>Cada hora, tras el asentamiento, el operador refresca el monitor y pulsa el botón de convoyes urgentes si hay sectores que lo piden.</summary>
        private static void MonitorOperator(GameManager g, int minute, MonitorLedger l)
        {
            if (minute % FmOperatorMinutes != 0 || minute < EnduranceState.SettleMinutes + 30) return;
            InspectMonitor(g, minute, l);
            if (l.Panel.RoadDue == 0) return;
            l.Presses++;
            var before = l.Panel.Cards.ToDictionary(c => c.Id, c => l.Panel.OrderOf(c.Id));
            l.Sent += FrontMonitorPanel.ResupplyAlerted(g, l.Panel);
            foreach (MonitorCard c in l.Panel.Cards)
            {
                UrgentResupplyCommand cmd = l.Panel.OrderOf(c.Id);
                if (cmd == null || cmd == before[c.Id]) continue;
                l.Orders.Add(cmd);
                if (c.Endurance < EnduranceLevel.Low || c.RoadPallets <= 0) l.OutsideAlert++;
            }
        }

        /// <summary>Refresca el monitor, comprueba que solo lee y anota el escalón de horda y la tarjeta de ZI.</summary>
        private static void InspectMonitor(GameManager g, int minute, MonitorLedger l)
        {
            if (minute < EnduranceState.SettleMinutes + 30) return;
            ulong before = g.ComputeStateHash();
            l.Model.Refresh(g);
            l.Refreshes++;
            if (g.ComputeStateHash() != before) l.ReadOnlyBreaks++;
            FrontMonitorPanel p = l.Panel;
            ThreatState threat = g.Context.Services.Get<ThreatState>();
            PerimeterState perimeter = g.Context.Services.Get<PerimeterState>();
            foreach (MonitorCard c in p.Cards)
            {
                FrontSector s = perimeter.Find(c.Id);
                if (threat.HordeOn(s) && !s.Fallen)
                {
                    l.HordeSamples++;
                    if (c.Threat == ThreatBand.Horde && c.ThreatLabel == "AMENAZA HORDA") l.HordeShown++;
                }
            }

            if (l.CardsSound < 0)
            {
                l.FirstCards = p.Cards.Select(c => c.Title + " · " + c.StatusLabel + " · " + c.ThreatLabel + " (" + c.ThreatText + ") · " + c.EnduranceText + " · "
                    + string.Join(" / ", c.Calibers.Select(b => b.Name + " " + b.HoursText)) + " · " + c.SquadsText).ToArray();
                bool ring = p.Sort == MonitorSort.Ring && p.Cards.Select(c => c.Id).SequenceEqual(perimeter.Sectors.Select(s => s.Sector.Id));
                bool cards = p.Cards.Count == 6 && p.Cards.All(c => c.StatusLabel.Length > 0 && c.ThreatLabel.StartsWith("AMENAZA ", StringComparison.Ordinal)
                    && c.ThreatText.Contains(" CONTACTOS/H ") && c.EnduranceText.StartsWith("TRC ", StringComparison.Ordinal) && c.Calibers.Count >= 2
                    && c.Calibers.All(b => b.Fill >= 0 && b.Fill <= 1 && b.InboundFill >= b.Fill && b.HoursText.Length > 0) && c.Calibers.Count(b => b.Limiting) == 1
                    && c.Squads.Count > 0 && c.Squads.All(q => q.Text.StartsWith(q.Callsign + " · ", StringComparison.Ordinal)));
                l.CardsSound = ring && cards && p.Marks.Count == 4 && p.HeaderText.StartsWith("6 SECTORES · 6 SOSTENIDOS", StringComparison.Ordinal) ? 1 : 0;
            }

            MonitorCard zi = p.Cards.First(c => c.Id == EnSector);
            if (l.Operator && !l.InboundSeen && l.FirstOrderAt > 0 && zi.InboundText.Length > 0)
            {
                l.InboundSeen = true;
                l.InboundCard = zi.InboundText;
                l.InboundRoad = zi.RoadText;
            }

            p.ToggleSort();
            l.TopUrgency = p.Cards[0].Callsign + " " + p.Cards[0].Urgency.ToString("0.0", CultureInfo.InvariantCulture) + " (" + p.Cards[0].EnduranceText + ")";
            p.ToggleSort();
            l.Header = p.HeaderText;
        }

        /// <summary>Contactos previstos por el monitor en el minuto que va a simularse (con el hostigamiento de la central de fuegos).</summary>
        private static void Forecast(GameManager g, MonitorLedger l)
        {
            ThreatState threat = g.Context.Services.Get<ThreatState>();
            PerimeterState perimeter = g.Context.Services.Get<PerimeterState>();
            if (!perimeter.Active) return;
            FireSupportState fires = g.Context.Services.Get<FireSupportState>();
            DayPhase phase = g.CurrentPhase;
            foreach (FrontSector s in perimeter.Sectors)
            {
                double perHour = threat.ContactsPerHour(s, phase, fires.Active ? fires.ContactFactor(s) : 1);
                l.Expected += perHour / 60;
            }

            l.ContactsBefore = perimeter.Sectors.Sum(s => s.Contacts);
            l.HordeRef = threat.Horde;
            l.HordeBefore = threat.Horde != null ? threat.Horde.Contacts : 0;
        }

        private static void ObserveMonitor(GameManager g, int minute, MonitorLedger l)
        {
            ThreatState threat = g.Context.Services.Get<ThreatState>();
            PerimeterState perimeter = g.Context.Services.Get<PerimeterState>();
            if (perimeter.Active)
            {
                // Contactos de la horda en curso en el minuto (si la horda cambia de registro en el minuto, se toma la nueva desde cero).
                int all = perimeter.Sectors.Sum(s => s.Contacts) - l.ContactsBefore;
                int horde = threat.Horde == null ? 0 : threat.Horde.Contacts - (ReferenceEquals(threat.Horde, l.HordeRef) ? l.HordeBefore : 0);
                l.HordeContacts += horde;
                l.Ordinary += all - horde;
            }

            if (minute % 60 == 0 && perimeter.Active)
            {
                FireSupportState fires = g.Context.Services.Get<FireSupportState>();
                foreach (FrontSector s in perimeter.Sectors)
                {
                    if (s.Fallen) continue;
                    double perHour = threat.ContactsPerHour(s, g.CurrentPhase, fires.Active ? fires.ContactFactor(s) : 1);
                    l.BandHours[(int)threat.BandOf(s, perHour)]++;
                    if (threat.PeakOn(s)) l.PeakHours++;
                }
            }

            EnduranceState e = g.Context.Services.Get<EnduranceState>();
            SectorEndurance zi = e.Active ? e.Find(EnSector) : null;
            if (zi != null && zi.Tracked && minute > EnduranceState.SettleMinutes)
            {
                if (zi.Level > l.Worst) l.Worst = zi.Level;
            }

            foreach (FrontSector s in perimeter.Sectors)
            {
                if (s.Sector.Id != EnSector) continue;
                foreach (Squad q in s.Squads) if (q.Status == SquadStatus.Posted && q.Ammo == AmmoStatus.Dry) l.DryMinutes++;
            }

            if (!l.Operator) return;
            ConvoyState convoys = g.Context.Services.Get<ConvoyState>();
            foreach (UrgentResupplyCommand o in l.Orders)
            {
                if (o.Result != ResupplyResult.Done || !l.Numbers.Add(o.Number)) continue;
                Convoy c = convoys.Find(o.Number);
                if (c == null || c.Target.Sector == null || c.Target.Sector.Id != o.SectorId) l.WrongTarget++;
                if (l.FirstOrderAt < 0)
                {
                    l.FirstOrderAt = minute;
                    l.FirstOrder = o.SectorId + " · " + o.Pallets + " PALÉS · " + o.Detail;
                }
            }

            foreach (Convoy c in convoys.Convoys)
            {
                if (l.Numbers.Contains(c.Number) && c.Phase >= ConvoyPhase.Unloading) l.Delivered.Add(c.Number);
            }
        }

        /// <summary>
        /// Ejercicio final sobre SIN MONITOR: la base recibe cajas de munición y el mando pulsa PUENTE AÉREO en
        /// la tarjeta de ZI (sin zona de toma: lanzamiento). Seis horas después, el tiempo de combate de ZI
        /// tiene que haber mejorado con la carga lanzada.
        /// </summary>
        private static bool AirDrill(GameManager g, MonitorLedger l, out string text)
        {
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            AirliftState air = g.Context.Services.Get<AirliftState>();
            FleetState fleet = g.Context.Services.Get<FleetState>();
            EnduranceState e = g.Context.Services.Get<EnduranceState>();
            foreach (string box in new[] { "box.556", "box.127", "box.762" })
            {
                ItemId item = eco.Catalog.Require(box);
                if (eco.Base.Capacity(item) < 400) eco.Base.SetCapacity(item, 400);
                eco.Base.SetAmount(item, 400);
            }

            l.Model.Refresh(g);
            MonitorCard zi = l.Panel.Cards.First(c => c.Id == EnSector);
            string card = zi.AirText;
            double hoursBefore = e.Find(EnSector).Hours;
            int helos = fleet.Units.Count(u => u.Definition.Airborne);
            UrgentResupplyCommand cmd = FrontMonitorPanel.Resupply(g, l.Panel, zi, ResupplyMeans.Air);
            g.Step(g.Config.TicksPerSecond);
            if (cmd == null)
            {
                text = "SIN ORDEN (" + card + ", " + helos + " HELICÓPTEROS)";
                return false;
            }

            AirSortie sortie = air.Sorties.FirstOrDefault(s => s.Number == cmd.Number);
            AirMode mode = sortie != null ? sortie.Mode : AirMode.Land;
            int dropped = air.TotalDropped;
            for (int i = 0; i < 6 * 60; i++) g.Step(g.Config.TicksPerSecond);
            double hoursAfter = e.Find(EnSector).Hours;
            l.Model.Refresh(g);
            text = card + " · " + cmd.Result + " · " + cmd.Detail + " · TRC ZI " + EnduranceState.Duration(hoursBefore) + " → " + EnduranceState.Duration(hoursAfter)
                   + " · " + (air.TotalDropped - dropped) + " CARGAS LANZADAS · " + helos + " HELICÓPTEROS";
            return cmd.Result == ResupplyResult.Done && sortie != null && mode == AirMode.Drop && card == "PUENTE AÉREO · LANZAMIENTO"
                   && air.TotalDropped > dropped && hoursAfter > hoursBefore + 4 && g.Context.Counters.Get(LogisticsCounters.UrgentFlights) == 1
                   && g.Log.FindLatestContaining("REABASTECIMIENTO URGENTE A ZI: ").IsValid;
        }
    }
}
