using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Endurance;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Orders;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int EnDays = 7;
        private const int EnRefillMinutes = 360;
        private const string EnSector = "sec.industrial_zone";
        private const double EnBasePallets = 12;

        /// <summary>Seguimiento del tiempo restante de combate de ZI en una columna.</summary>
        private sealed class EnduranceLedger
        {
            public readonly bool Orders;
            public readonly int[] LevelMinutes = new int[5];
            public readonly int[] FirstAt = { -1, -1, -1, -1, -1 };
            public readonly string[] FirstText = new string[5];
            public readonly Precedence[] FirstPrecedence = new Precedence[5];
            public EnduranceLevel Worst, Previous;
            public double MinHours = double.PositiveInfinity;
            public int MinHoursAt = -1;
            public string Summary = string.Empty;
            public int LowAt = -1, CriticalAt = -1, DryAt = -1;
            public double PredictedLow = -1, ForecastLow = -1, PredictedCritical = -1, ForecastCritical = -1;
            public string LowCaliber = string.Empty, CriticalCaliber = string.Empty;
            public int ForecastBreaches, ForecastSamples;
            public int Dispatches, ByCombat;
            public double MaxHoursAtDispatch = -1, PrevHours = double.NaN;
            public string FirstDispatch = string.Empty;
            public int InboundAt = -1;
            public double InboundHours, InboundOnSite;
            public string InboundText = string.Empty;
            public int DryMinutes;
            public string Recovered = string.Empty;

            public EnduranceLedger(bool orders) => Orders = orders;
        }

        /// <summary>
        /// 0.0.48: tiempo restante de combate en flujo real. Dos campañas con la misma semilla y amenaza
        /// natural; convoyes simulados cada 6 h reponen todos los puestos menos la munición de la Zona
        /// Industrial (ZI). En SIN REPOSICIÓN nadie lleva munición a ZI: el tiempo baja nivel a nivel y se
        /// compara el agotamiento previsto con el real. En ORDEN POR TRC una orden permanente de palés de
        /// Base Central a ZI dispara por tiempo restante de combate bajo 24 h, con convoyes reales y los
        /// palés de munición de la base repuestos cada 6 h; la gemela se guarda y se carga con un convoy en
        /// camino. Comprueba el seguimiento y su resumen, los niveles con sus partes, la previsión, el
        /// disparo de la orden, lo que va en camino, el panel, el parte de situación, la gemela y el coste.
        /// </summary>
        private static void Endurance(Report report, ulong seed)
        {
            GameManager dry = Program.CreateGame(seed);
            GameManager cmd = Program.CreateGame(seed);
            GameManager twin = Program.CreateGame(seed);
            foreach (GameManager g in new[] { dry, cmd, twin })
            {
                g.Start();
                g.Step(1);
            }

            var ledgers = new Dictionary<GameManager, EnduranceLedger> { [dry] = new EnduranceLedger(false), [cmd] = new EnduranceLedger(true), [twin] = new EnduranceLedger(true) };
            int tps = cmd.Config.TicksPerSecond;
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;
            string[] panelText = null;
            bool panelSound = false;
            for (int minute = 1; minute <= EnDays * 1440; minute++)
            {
                foreach (GameManager g in new[] { dry, cmd, twin }) EnduranceActionsOf(g, minute, g != dry);
                foreach (GameManager g in new[] { dry, cmd, twin }) g.Step(tps);
                foreach (GameManager g in new[] { dry, cmd }) ObserveEndurance(g, minute, ledgers[g]);

                // Panel de SIN REPOSICIÓN al entrar ZI en tiempo crítico.
                EnduranceLedger ld = ledgers[dry];
                if (panelText == null && ld.CriticalAt == minute)
                {
                    var model = new PerimeterModel();
                    model.Select(EnSector);
                    model.Refresh(dry);
                    EndurancePanel p = model.Endurance;
                    PerimeterSectorRow zi = model.Sectors.First(r => r.Id == EnSector);
                    panelText = new[] { p.LevelLabel + " · " + p.HoursText, p.HeaderText, p.LimitText, p.ForecastText, p.ThresholdText }
                        .Concat(p.Calibers.SelectMany(c => new[] { c.Title, "   " + c.HoursText, "   " + c.StockText, "   " + c.RateText }))
                        .Concat(p.Squads.Select(s => s.Callsign + " · " + s.Text))
                        .Concat(new[] { p.TrendText, p.HistoryText, p.FrontText, zi.EnduranceText, model.EnduranceSummary }).ToArray();
                    panelSound = p.Visible && p.Tracked && p.Alert && p.Level >= EnduranceLevel.Critical && p.LimitText.StartsWith("LIMITA ", StringComparison.Ordinal)
                        && p.Calibers.Count >= 3 && p.Calibers.Count(c => c.Limiting) == 1 && p.Squads.Count > 0 && p.Front.Count == 6
                        && zi.EnduranceText.StartsWith("TRC ", StringComparison.Ordinal) && zi.EnduranceText.EndsWith(p.LevelLabel, StringComparison.Ordinal)
                        && p.HeaderText.Contains(p.LevelLabel + " DESDE EL D+")
                        && model.EnduranceSummary.Contains("MENOR TIEMPO ZI") && p.TrendText.StartsWith("ÚLTIMAS 24 H: MÍNIMO ", StringComparison.Ordinal);
                }

                // Gemela de ORDEN POR TRC guardada y cargada con un convoy en camino a ZI.
                EnduranceLedger lc = ledgers[cmd];
                if (!reloaded && lc.InboundAt > 0 && minute == lc.InboundAt + 10)
                {
                    reloaded = true;
                    reloadMinute = minute;
                    EnduranceState a = twin.Context.Services.Get<EnduranceState>();
                    SectorEndurance ea = a.Find(EnSector);
                    reloadState = "ZI " + EnduranceState.Duration(ea.Hours) + " (EN EL SECTOR " + EnduranceState.Duration(ea.OnSiteHours) + ") · " + a.Label(ea.Level)
                        + " · " + string.Join(", ", ea.Lines.Where(x => x.InboundLots > 0).Select(x => EnduranceState.CaliberText(x.Definition) + " " + EnduranceState.InboundText(x)));
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                    bool sameHash = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    EnduranceState b = loaded ? load.Game.Context.Services.Get<EnduranceState>() : null;
                    bool sameTimes = b != null && a.Minute == b.Minute && a.TotalAlerts == b.TotalAlerts
                        && a.Sectors.Select(s => s.Level + "/" + s.Worst + "/" + s.Hours.ToString("R", CultureInfo.InvariantCulture)).SequenceEqual(b.Sectors.Select(s => s.Level + "/" + s.Worst + "/" + s.Hours.ToString("R", CultureInfo.InvariantCulture)))
                        && b.Find(EnSector).Lines.Sum(x => x.InboundLots) == ea.Lines.Sum(x => x.InboundLots) && b.Find(EnSector).Lines.Sum(x => x.InboundLots) > 0;
                    reloadMatches = loaded && sameHash && sameTimes;
                    if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA") + (sameTimes ? string.Empty : " · TIEMPOS DISTINTOS");
                    twin.Dispose();
                    twin = load.Game;
                }
            }

            bool twinSame = reloaded && twin.ComputeStateHash() == cmd.ComputeStateHash();
            EnduranceLedger lDry = ledgers[dry], lCmd = ledgers[cmd];
            foreach (var row in new[] { ("SIN REPOSICIÓN", dry, lDry), ("ORDEN POR TRC", cmd, lCmd) })
            {
                EnduranceLedger l = row.Item3;
                EnduranceState s = row.Item2.Context.Services.Get<EnduranceState>();
                Line(row.Item1 + ": ZI PEOR NIVEL " + s.Label(l.Worst) + " · MÍNIMO " + EnduranceState.Duration(l.MinHours) + " EL " + ThreatWhen(l.MinHoursAt) + " · MINUTOS POR NIVEL "
                    + string.Join(", ", Enumerable.Range(0, 5).Select(i => s.Label((EnduranceLevel)i) + " " + l.LevelMinutes[i])) + " · " + l.DryMinutes + " MIN-ESCUADRA SIN MUNICIÓN");
                Line("   FRENTE: " + s.TotalAlerts + " AVISOS · " + s.TotalCritical + " EN CRÍTICO · " + s.TotalExhausted + " AGOTÁNDOSE · " + s.SitrepClause());
                for (int i = 1; i < 5; i++) if (l.FirstAt[i] > 0) Line("   " + ThreatWhen(l.FirstAt[i]) + " [" + l.FirstPrecedence[i] + "] " + l.FirstText[i]);
            }

            // 0.0.91: el desvío se mide frente a la hora prudente, la más temprana entre el consumo actual y el perfil de 24 h,
            // que es la que da el parte cuando el sector entra en sus horas de más fuego.
            double prudentLow = Math.Min(lDry.PredictedLow, lDry.ForecastLow), prudentCritical = Math.Min(lDry.PredictedCritical, lDry.ForecastCritical);
            double errorLow = lDry.DryAt > 0 && lDry.PredictedLow > 0 ? (lDry.DryAt - prudentLow) / 60.0 : double.NaN;
            double errorCritical = lDry.DryAt > 0 && lDry.PredictedCritical > 0 ? (lDry.DryAt - prudentCritical) / 60.0 : double.NaN;
            bool prudentPart = lDry.ForecastCritical > lDry.PredictedCritical - 60 || lDry.FirstText[(int)EnduranceLevel.Critical].Contains("; CON EL PERFIL DE FUEGO DE 24 H, HACIA LAS ");
            Line("PREVISIÓN (SIN REPOSICIÓN): AL ENTRAR EN BAJO (" + ThreatWhen(lDry.LowAt) + ", LIMITA " + lDry.LowCaliber + ") AGOTAMIENTO PREVISTO EL " + ThreatWhen((int)lDry.PredictedLow)
                + " (PERFIL DE 24 H: " + ThreatWhen((int)lDry.ForecastLow) + ") · AL ENTRAR EN CRÍTICO (" + ThreatWhen(lDry.CriticalAt) + ", LIMITA " + lDry.CriticalCaliber + ") PREVISTO EL "
                + ThreatWhen((int)lDry.PredictedCritical) + " (PERFIL: " + ThreatWhen((int)lDry.ForecastCritical) + ") · PRIMERA ESCUADRA SIN MUNICIÓN DEL CALIBRE EL " + ThreatWhen(lDry.DryAt)
                + " · DESVÍO " + Hrs(errorLow) + " DESDE BAJO, " + Hrs(errorCritical) + " DESDE CRÍTICO · PREVISIÓN MÁS OPTIMISTA QUE EL CONSUMO ACTUAL EN " + lDry.ForecastBreaches + " DE " + lDry.ForecastSamples + " MEDIDAS");
            Line("ORDEN POR TRC: " + lCmd.Dispatches + " CONVOYES, " + lCmd.ByCombat + " POR TIEMPO DE COMBATE · TIEMPO MÁXIMO AL DESPACHAR " + EnduranceState.Duration(lCmd.MaxHoursAtDispatch));
            Line("   " + (lCmd.FirstDispatch.Length > 0 ? lCmd.FirstDispatch : "SIN DESPACHO POR TIEMPO DE COMBATE"));
            Line("   EN CAMINO (" + ThreatWhen(lCmd.InboundAt) + "): ZI " + EnduranceState.Duration(lCmd.InboundHours) + " CONTANDO LO QUE LLEGA, " + EnduranceState.Duration(lCmd.InboundOnSite) + " CON LO DEL SECTOR · " + lCmd.InboundText);
            Line("   " + (lCmd.Recovered.Length > 0 ? lCmd.Recovered : "SIN PARTE DE MEJORA"));
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);
            if (panelText != null) foreach (string t in panelText) Line("   " + t);
            string sitrep = cmd.Context.Services.Get<PerimeterState>().LastSitrep;
            int at = sitrep.IndexOf("TIEMPO RESTANTE DE COMBATE: ", StringComparison.Ordinal);
            Line(at >= 0 ? sitrep.Substring(at) : "SIN TIEMPO DE COMBATE EN EL PARTE: " + sitrep);

            EnduranceState eDry = dry.Context.Services.Get<EnduranceState>(), eCmd = cmd.Context.Services.Get<EnduranceState>();
            bool summaryOk = lDry.Summary.StartsWith("TIEMPO RESTANTE DE COMBATE EN SEGUIMIENTO: PN ", StringComparison.Ordinal) && lCmd.Summary.Length > 0
                && eDry.Active && eCmd.Active && eCmd.Sectors.All(s => s.Tracked);
            // Los niveles alcanzados llegan en orden (un contacto fuerte puede saltarse alguno) con la precedencia del catálogo.
            bool ladder = lDry.FirstAt[1] > 0 && lDry.FirstAt[2] > 0 && lDry.FirstAt[4] > 0 && lDry.Worst == EnduranceLevel.Exhausted
                && lDry.FirstText[2].Contains("NADA EN CAMINO") && (lDry.FirstText[4].Contains("AGOTAMIENTO PREVISTO HACIA LAS ") || lDry.FirstText[4].Contains(" AGOTADA EN EL SECTOR"));
            int last = 0;
            for (int i = 1; i < 5; i++)
            {
                if (lDry.FirstAt[i] < 0) continue;
                if (lDry.FirstAt[i] < last || lDry.FirstPrecedence[i] != (Precedence)eDry.LevelDefinition((EnduranceLevel)i).Precedence) ladder = false;
                last = lDry.FirstAt[i];
            }

            // Previsión prudente: el agotamiento real no llega más de 2 h antes de lo previsto, ni con el perfil de 24 h.
            bool forecast = !double.IsNaN(errorCritical) && errorCritical >= -2 && !double.IsNaN(errorLow) && errorLow >= -2
                && lDry.DryAt >= lDry.ForecastLow - 120 && lDry.DryAt >= lDry.ForecastCritical - 120 && lDry.ForecastBreaches == 0 && lDry.ForecastSamples > 0 && prudentPart;
            bool orders = lCmd.Dispatches >= 2 && lCmd.ByCombat == lCmd.Dispatches && lCmd.MaxHoursAtDispatch < RouteOrderState.DefaultCombatHours
                && lCmd.FirstDispatch.Contains("EN FORMACIÓN POR TIEMPO RESTANTE DE COMBATE DE ZI ") && lCmd.FirstDispatch.Contains(", MÍNIMO 24 H");
            bool inbound = lCmd.InboundAt > 0 && lCmd.InboundHours > lCmd.InboundOnSite && lCmd.InboundText.Contains("EN CAMINO: ") && lCmd.InboundText.Contains("EN EL CONVOY ");
            bool held = lCmd.Worst <= EnduranceLevel.Low && lCmd.DryMinutes < lDry.DryMinutes && lDry.Worst == EnduranceLevel.Exhausted;
            report.Check("TRC: seguimiento desde el enlace y, tras el asentamiento, resumen del frente con el tiempo de cada sector", summaryOk);
            report.Check("TRC: sin munición para ZI el tiempo empeora hasta AGOTÁNDOSE, cada nivel con su parte y la precedencia del catálogo (AJUSTADO R, BAJO P, CRÍTICO O, AGOTÁNDOSE Z)", ladder);
            report.Check("TRC: previsión prudente: el agotamiento real no llega más de 2 h antes de la hora prudente al entrar en BAJO y en CRÍTICO, el parte de CRÍTICO la da cuando el perfil la adelanta y el perfil de 24 h nunca es más optimista", forecast);
            report.Check("ORDEN POR TRC: los convoyes a ZI salen por tiempo restante de combate bajo 24 h, con ese motivo en el parte", orders);
            report.Check("ORDEN POR TRC: lo que va en camino cuenta en el tiempo de ZI, con el convoy y su llegada", inbound);
            report.Check("ORDEN POR TRC: ZI no pasa de BAJO y pasa menos tiempo sin munición que sin reposición, que llega a AGOTÁNDOSE", held);
            report.Check("PANEL TIEMPO RESTANTE DE COMBATE: nivel, calibre que limita, previsión, calibres, escuadras, historial, frente y marca TRC de ZI en crítico o peor", panelSound);
            report.Check("TRC: el parte de situación lleva el tiempo de cada sector", at >= 0 && sitrep.Substring(at).Contains("ZI "));
            report.Check("TRC: gemela guardada con un convoy en camino a ZI, idéntica hasta el final", reloadMatches && twinSame);

            const int measured = 3000;
            var watchModel = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++)
            {
                var m = new PerimeterModel();
                m.Select(EnSector);
                m.Refresh(cmd);
            }

            watchModel.Stop();
            double msRefresh = watchModel.Elapsed.TotalMilliseconds / 20;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            cmd.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON EL TIEMPO DE COMBATE Y LA ORDEN POR TRC: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture)
                 + " B/CICLO · REFRESCO DE LA PESTAÑA CON EL PANEL " + msRefresh.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
            report.Check("TRC: coste estable (< 45 µs y < 128 B por ciclo; refresco de la pestaña < 10 ms)", usPerTick < 45 && bytesPerTick < 128 && msRefresh < 10);
            dry.Dispose();
            cmd.Dispose();
            twin.Dispose();
        }

        private static string Hrs(double hours) => double.IsNaN(hours) ? "SIN DATO" : (hours >= 0 ? "+" : "−") + Math.Abs(hours).ToString("0.0", CultureInfo.InvariantCulture) + " H";

        /// <summary>Minuto del escenario (0 = D+0 06:00) en fecha de campaña.</summary>
        private static string ThreatWhen(int minute) => minute < 0 ? "SIN DATO" : Retaguardia.Combat.Threat.ThreatState.When(minute + 6 * 60);

        /// <summary>
        /// Minuto 1: centro de rutas y enlace. Minuto 70 (ORDEN POR TRC): orden permanente de palés de Base
        /// Central a ZI con disparo por tiempo restante de combate. Cada 6 h, convoyes simulados: cada línea
        /// de cada puesto a 3 días de su gasto salvo la munición de ZI; en ORDEN POR TRC, la base repone
        /// sus palés de munición y su gasóleo.
        /// </summary>
        private static void EnduranceActionsOf(GameManager g, int minute, bool orders)
        {
            UnlockState unlocks = g.Context.Services.Get<UnlockState>();
            if (minute == 1)
            {
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently(PerimeterState.Unlock);
                return;
            }

            // 0.0.51: ZI en explotación intensiva en las tres columnas (con CE sostenido su consumo vuelve a pesar).
            HoldIntensive(g, EnSector);

            // La orden se registra con el tiempo de combate ya asentado: todos sus convoyes salen por él.
            if (minute == EnduranceState.SettleMinutes + 10 && orders)
            {
                unlocks.GrantSilently(RouteOrderState.Unlock);
                BaseAmmo(g);
                g.Enqueue(new CreateRouteOrderCommand(string.Empty, EnSector, ConvoyKind.Pallets, RouteOrderTrigger.Endurance));
                return;
            }

            if (minute % EnRefillMinutes != 0) return;
            OutpostState outposts = g.Context.Services.Get<OutpostState>();
            AmmunitionState ammo = g.Context.Services.Get<AmmunitionState>();
            if (!outposts.Initialized || !ammo.Active) return;
            foreach (Outpost o in outposts.Outposts)
            {
                foreach (OutpostUpkeepLine l in o.Lines)
                {
                    if (o.Sector.Id == EnSector && ammo.OfItem(l.Item) != null) continue;
                    double target = Math.Ceiling(o.RateOf(l, 1) * OutpostState.InitialDays);
                    if (o.Stock.Get(l.Item) < target) o.Stock.SetAmount(l.Item, target);
                }
            }

            if (orders) BaseAmmo(g);
        }

        /// <summary>Producción simulada de la base: palés de cada calibre y gasóleo para los convoyes.</summary>
        private static void BaseAmmo(GameManager g)
        {
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            DockState dock = g.Context.Services.Get<DockState>();
            AmmunitionState ammo = g.Context.Services.Get<AmmunitionState>();
            foreach (PalletRule r in dock.Rules)
            {
                if (ammo.OfItem(r.Box) == null) continue;
                if (eco.Base.Capacity(r.Pallet) < EnBasePallets) eco.Base.SetCapacity(r.Pallet, EnBasePallets);
                if (eco.Base.Get(r.Pallet) < EnBasePallets) eco.Base.SetAmount(r.Pallet, EnBasePallets);
            }

            ItemId fuel = eco.Catalog.Require("res.fuel");
            if (eco.Base.Get(fuel) < 3000)
            {
                if (eco.Base.Capacity(fuel) < 3000) eco.Base.SetCapacity(fuel, 3000);
                eco.Base.SetAmount(fuel, 3000);
            }
        }

        private static void ObserveEndurance(GameManager g, int minute, EnduranceLedger l)
        {
            EnduranceState s = g.Context.Services.Get<EnduranceState>();
            if (l.Summary.Length == 0)
            {
                string m = g.Log.FindLatestContaining("TIEMPO RESTANTE DE COMBATE EN SEGUIMIENTO: ").Message;
                if (m != null) l.Summary = m;
            }

            if (!s.Active || s.Minute <= EnduranceState.SettleMinutes) return;
            SectorEndurance e = s.Find(EnSector);
            if (!e.Tracked) return;
            l.LevelMinutes[(int)e.Level]++;
            if (e.Level > l.Worst) l.Worst = e.Level;
            if (e.Hours < l.MinHours)
            {
                l.MinHours = e.Hours;
                l.MinHoursAt = minute;
            }

            for (int i = 0; i < e.Front.Squads.Count; i++)
            {
                Squad q = e.Front.Squads[i];
                if (q.Status == SquadStatus.Posted && q.Ammo == AmmoStatus.Dry) l.DryMinutes++;
            }

            bool worse = e.Level > l.Previous;
            l.Previous = e.Level;
            if (worse && l.FirstAt[(int)e.Level] < 0)
            {
                l.FirstAt[(int)e.Level] = minute;
                LogEntry entry = g.Log.FindLatestContaining("ZI: TIEMPO RESTANTE DE COMBATE " + s.Label(e.Level));
                l.FirstText[(int)e.Level] = entry.IsValid ? entry.Message : "SIN PARTE";
                l.FirstPrecedence[(int)e.Level] = entry.Precedence;
            }

            if (e.Limiting != null && !double.IsInfinity(e.Hours) && e.Hours < EnduranceState.HorizonHours)
            {
                l.ForecastSamples++;
                if (e.ForecastHours > e.Hours + 1e-9) l.ForecastBreaches++;
            }

            if (!l.Orders)
            {
                if (l.LowAt < 0 && e.Level >= EnduranceLevel.Low && e.Limiting != null)
                {
                    l.LowAt = minute;
                    l.LowCaliber = e.Limiting.Definition.ShortName;
                    l.PredictedLow = minute + e.Hours * 60;
                    l.ForecastLow = minute + e.ForecastHours * 60;
                }

                if (l.CriticalAt < 0 && e.Level >= EnduranceLevel.Critical && e.Limiting != null)
                {
                    l.CriticalAt = minute;
                    l.CriticalCaliber = e.Limiting.Definition.ShortName;
                    l.PredictedCritical = minute + e.Hours * 60;
                    l.ForecastCritical = minute + e.ForecastHours * 60;
                }

                if (l.CriticalAt > 0 && l.DryAt < 0)
                {
                    EnduranceLine line = e.Lines.First(x => x.Definition.ShortName == l.CriticalCaliber);
                    bool empty = line.Depot <= 1e-9 && e.Front.Squads.Any(q => q.Status == SquadStatus.Posted && q.Definition.Caliber == line.Definition && q.Ammo == AmmoStatus.Dry);
                    if (empty) l.DryAt = minute;
                }

                return;
            }

            RouteOrderState orders = g.Context.Services.Get<RouteOrderState>();
            if (orders.Orders.Count == 0) return;
            StandingRouteOrder o = orders.Orders[0];
            if (o.Dispatched > l.Dispatches)
            {
                l.Dispatches = o.Dispatched;
                LogEntry entry = g.Log.FindLatestContaining(o.Label + ": " + ConvoyState.ConvoyPrefix + o.LastConvoy + " EN FORMACIÓN POR ");
                if (entry.IsValid && entry.Message.Contains("EN FORMACIÓN POR TIEMPO RESTANTE DE COMBATE"))
                {
                    l.ByCombat++;
                    if (l.FirstDispatch.Length == 0) l.FirstDispatch = entry.Message;
                }

                // La orden lee el tiempo medido en el minuto anterior: la logística va antes que el frente.
                l.MaxHoursAtDispatch = Math.Max(l.MaxHoursAtDispatch, l.PrevHours);
            }

            l.PrevHours = e.Hours;

            if (l.InboundAt < 0 && e.Limiting != null && e.Lines.Any(x => x.InboundLots > 0))
            {
                l.InboundAt = minute;
                l.InboundHours = e.Hours;
                l.InboundOnSite = e.OnSiteHours;
                l.InboundText = string.Join(" · ", e.Lines.Where(x => x.InboundLots > 0).Select(x => EnduranceState.CaliberText(x.Definition) + " " + EnduranceState.InboundText(x)));
            }

            if (l.Recovered.Length == 0)
            {
                string m = g.Log.FindLatestContaining("ZI: TIEMPO RESTANTE DE COMBATE AJUSTADO, ").Message ?? g.Log.FindLatestContaining("ZI: TIEMPO RESTANTE DE COMBATE SOSTENIDO, ").Message;
                if (m != null) l.Recovered = m;
            }
        }
    }
}
