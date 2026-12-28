using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int ThreatDays = 16;

        private static readonly string[] ListeningUpgrades = { "upg.front.listening", "upg.front.listening" };

        /// <summary>Seguimiento de la amenaza de una columna.</summary>
        private sealed class ThreatLedger
        {
            public readonly PerimeterLedger Material = new PerimeterLedger();
            public int Upgrades;
            public bool PlanSet;
            public readonly List<int> StageDays = new List<int>();
            public readonly List<string> StageIds = new List<string>();
            public readonly List<int[]> StageContacts = new List<int[]>();
            public readonly List<ActivityPeak> Peaks = new List<ActivityPeak>();
            public readonly List<long> PeakLeads = new List<long>();
            public readonly List<bool> PeakRaised = new List<bool>();
            public readonly List<Horde> Hordes = new List<Horde>();
            public readonly List<int> HordeWaves = new List<int>();
            public readonly List<long> HordeLeads = new List<long>();
            public readonly List<bool> HordeRaised = new List<bool>();
            public ActivityPeak Peak;
            public Horde Horde;
            public string Stage = string.Empty;
        }

        /// <summary>
        /// 0.0.44: motor de amenaza en flujo real. Tres campañas de dieciséis días con la misma semilla
        /// y amenaza natural, del enlace a la ofensiva general. SIN PLAN no da órdenes; ALERTA pone en
        /// vigor el plan de alerta a postura reforzada y compra en la primera hora dos niveles de puestos
        /// de escucha avanzados con material del Alto Mando. La gemela sigue a ALERTA y se guarda y carga
        /// a mitad de una horda. Comprueba las cinco fases por día de campaña, la composición de cada
        /// fase, los picos de actividad con su preaviso, las noches de horda previstas por el catálogo,
        /// sus oleadas entre las 2200 y la 0100, la saturación del fuego, el plan de alerta, el panel
        /// INTELIGENCIA Y AMENAZA, la gemela y el coste.
        /// </summary>
        private static void Threat(Report report, ulong seed)
        {
            GameManager open = Program.NoUpkeep(Program.CreateGame(seed));
            GameManager alert = Program.NoUpkeep(Program.CreateGame(seed));
            GameManager twin = Program.NoUpkeep(Program.CreateGame(seed));
            foreach (GameManager g in new[] { open, alert, twin })
            {
                g.Start();
                g.Step(1);
            }

            var ledgers = new Dictionary<GameManager, ThreatLedger> { [open] = new ThreatLedger(), [alert] = new ThreatLedger(), [twin] = new ThreatLedger() };
            int tps = alert.Config.TicksPerSecond;
            GameCatalog catalog = alert.Context.Services.Get<GameCatalog>();
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;
            for (int minute = 1; minute <= ThreatDays * 1440; minute++)
            {
                ThreatActionsOf(open, minute, false, ledgers[open]);
                ThreatActionsOf(alert, minute, true, ledgers[alert]);
                ThreatActionsOf(twin, minute, true, ledgers[twin]);
                foreach (GameManager g in new[] { open, alert, twin }) g.Step(tps);
                foreach (GameManager g in new[] { open, alert }) Observe(g, ledgers[g]);

                ThreatState tt = twin.Context.Services.Get<ThreatState>();
                if (!reloaded && ((minute >= 7 * 1440 && tt.Horde != null && tt.Horde.Started && tt.Horde.Wave < tt.Horde.Waves) || minute >= 9 * 1440))
                {
                    reloaded = true;
                    reloadMinute = minute;
                    reloadState = tt.Stage.Id + (tt.Horde != null ? " · HORDA SOBRE " + tt.Horde.Sector.Callsign + ", OLEADA " + tt.Horde.Wave + " DE " + tt.Horde.Waves + ", " + tt.Horde.Remaining
                        + " POR LLEGAR" : " · SIN HORDA") + " · " + tt.TotalPeaks + " PICOS · " + tt.TotalHordes + " HORDAS · " + tt.Reports.Count + " PARTES";
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.NoUpkeep(Program.CreateGameUnstarted(cfg)), twin.Config);
                    ThreatState restored = load.Game != null ? load.Game.Context.Services.Get<ThreatState>() : null;
                    bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                    bool sameHash = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    bool sameThreat = restored != null && restored.Stage == tt.Stage && restored.Plan == tt.Plan && restored.TotalHordes == tt.TotalHordes
                        && (tt.Horde == null) == (restored.Horde == null) && (tt.Horde == null || (restored.Horde.Wave == tt.Horde.Wave && restored.Horde.Remaining == tt.Horde.Remaining))
                        && restored.Reports.Select(r => r.Text).SequenceEqual(tt.Reports.Select(r => r.Text));
                    reloadMatches = loaded && sameHash && sameThreat;
                    if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA") + (sameThreat ? string.Empty : " · AMENAZA DISTINTA");
                    ThreatLedger twinLedger = ledgers[twin];
                    twin.Dispose();
                    twin = load.Game;
                    ledgers[twin] = twinLedger;
                }
            }

            ThreatState tOpen = open.Context.Services.Get<ThreatState>(), tAlert = alert.Context.Services.Get<ThreatState>();
            PerimeterState pOpen = open.Context.Services.Get<PerimeterState>(), pAlert = alert.Context.Services.Get<PerimeterState>();
            ThreatLedger lo = ledgers[open], la = ledgers[alert];
            foreach (GameManager g in new[] { open, alert }) Close(g, ledgers[g]);

            // Noches de horda que dicta el catálogo (regla de la Sección de Inteligencia).
            var expectedNights = new List<int>();
            int next = -1;
            ThreatStageDefinition prev = null;
            for (int day = 0; day < ThreatDays; day++)
            {
                ThreatStageDefinition st = catalog.StageForDay(day);
                if (st != prev && st.HordeEvery > 0) next = next < 0 ? day + 1 : Math.Min(next, day + st.HordeEvery);
                prev = st;
                if (st.HordeEvery > 0 && next >= 0 && day >= next)
                {
                    expectedNights.Add(day);
                    next = day + st.HordeEvery;
                }
            }

            var expectedStageDays = catalog.ThreatStages.Skip(1).Where(s => s.FromDay < ThreatDays).Select(s => s.FromDay).ToList();
            foreach (var row in new[] { ("SIN PLAN", open, tOpen, pOpen, lo), ("ALERTA", alert, tAlert, pAlert, la) })
            {
                ThreatState t = row.Item3;
                ThreatLedger l = row.Item5;
                GarrisonState gs = row.Item2.Context.Services.Get<GarrisonState>();
                int hordeCas = l.Hordes.Sum(h => h.Casualties), hordeContacts = l.Hordes.Sum(h => h.Contacts);
                int allCas = gs.TotalKilled + gs.TotalWounded + gs.TotalEvacuated, ordinary = row.Item4.TotalContacts - hordeContacts;
                Line(row.Item1 + ": FASES EN LOS DÍAS " + string.Join(", ", l.StageDays) + " · " + t.TotalPeaks + " PICOS · " + t.TotalHordes + " HORDAS (" + t.TotalWaves + " OLEADAS, "
                    + t.TotalHordeInfected + " INFECTADOS, " + t.TotalHordeBreaches + " INFILTRACIONES) · " + row.Item4.TotalContacts + " CONTACTOS · BAJAS " + allCas + " (" + gs.TotalKilled
                    + " MUERTOS), EN HORDA " + hordeCas + " · BAJAS POR CONTACTO: HORDA " + F(Math.Round(hordeContacts > 0 ? (double)hordeCas / hordeContacts : 0, 3))
                    + ", ORDINARIO " + F(Math.Round(ordinary > 0 ? (double)(allCas - hordeCas) / ordinary : 0, 3)) + " · " + t.TotalRaised + " ELEVACIONES DEL PLAN");
                for (int k = 0; k < l.StageContacts.Count; k++)
                {
                    int[] c = l.StageContacts[k];
                    int total = c.Sum();
                    Line("   " + l.StageIds[k] + ": " + total + " INFECTADOS ABATIDOS · " + string.Join(", ", catalog.Infected.Select(i => i.Name + " " + (total > 0 ? Math.Round(100.0 * c[i.Index] / total) : 0) + " %")));
                }

                foreach (Horde h in l.Hordes)
                {
                    Line("   HORDA D+" + (h.Night - t.LinkDay) + " " + ThreatState.Clock(h.StartAt) + " SOBRE " + h.Sector.Callsign + ": " + h.Total + " EN " + h.Waves + " OLEADAS · " + h.Contacts
                        + " GRUPOS · BAJAS " + h.Casualties + " (" + h.Dead + " MUERTOS) · " + h.Breaches + " INFILTRACIONES");
                }
            }

            double peakRate = la.Peaks.Sum(p => p.Contacts) / Math.Max(1e-9, la.Peaks.Sum(p => (p.EndAt - p.StartAt) / 60.0));
            int alertHordeContacts = la.Hordes.Sum(h => h.Contacts);
            double baseRate = (pAlert.TotalContacts - alertHordeContacts) / (pAlert.Sectors.Count * (pAlert.Minute / 60.0));
            Line("PICOS (ALERTA): " + la.Peaks.Count + " · PREAVISO " + string.Join("/", la.PeakLeads.Distinct().Select(x => x + " MIN")) + " · CONTACTOS POR HORA EN EL SECTOR DEL PICO "
                + F(Math.Round(peakRate, 2)) + " FRENTE A " + F(Math.Round(baseRate, 2)) + " DE MEDIA POR SECTOR");
            Line("NOCHES DE HORDA PREVISTAS POR EL CATÁLOGO: " + string.Join(", ", expectedNights) + " · SIN PLAN " + string.Join(", ", lo.Hordes.Select(h => h.Night - tOpen.LinkDay))
                + " · ALERTA " + string.Join(", ", la.Hordes.Select(h => h.Night - tAlert.LinkDay)));
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);
            foreach (string fragment in new[] { "LA AMENAZA SOBRE EL PERÍMETRO PASA A FASE 5", "PICO DE ACTIVIDAD PREVISTO", "HORDA EN APROXIMACIÓN", "HORDA, OLEADA 1 DE", "HORDA RECHAZADA", "PLAN DE ALERTA: " })
            {
                string msg = alert.Log.FindLatestContaining(fragment).Message;
                Line(msg ?? "SIN MENSAJE: " + fragment);
            }

            string sitrep = pAlert.LastSitrep;
            Line(sitrep.Length > 300 ? "…" + sitrep.Substring(sitrep.Length - 300) : sitrep);
            var model = new PerimeterModel();
            model.Refresh(alert);
            ThreatPanel panel = model.Threat;
            foreach (string s in new[] { panel.StageText, panel.MixText, panel.PeakText, panel.HordeText, panel.WarningText, panel.PlanText, panel.TotalsText, panel.KillsText }) Line(s);
            foreach (IntelLine r in panel.Hordes.Take(2)) Line("   " + r.Text);

            InfectedDefinition walker = catalog.InfectedOf(InfectedKind.Walker), armored = catalog.InfectedOf(InfectedKind.Armored);
            bool Shares(ThreatLedger l)
            {
                if (l.StageContacts.Count != catalog.ThreatStages.Count) return false;
                double lastWalker = 1.01;
                for (int k = 0; k < l.StageContacts.Count; k++)
                {
                    int[] c = l.StageContacts[k];
                    int total = c.Sum();
                    ThreatStageDefinition st = catalog.ThreatStages.First(s => s.Id == l.StageIds[k]);
                    if (total < 20) return false;
                    double w = (double)c[walker.Index] / total;
                    if (w > lastWalker + 0.05) return false;
                    lastWalker = w;
                    for (int i = 0; i < catalog.Infected.Count; i++) if (st.Share(catalog.Infected[i]) == 0 && c[i] > 0) return false;
                }

                return l.StageContacts[l.StageContacts.Count - 1][armored.Index] > 0;
            }

            bool Nights(ThreatState t, ThreatLedger l) => l.Hordes.Select(h => h.Night - t.LinkDay).SequenceEqual(expectedNights) && t.TotalHordes == expectedNights.Count;

            bool HordesSound(ThreatLedger l, ThreatState t)
            {
                for (int i = 0; i < l.Hordes.Count; i++)
                {
                    Horde h = l.Hordes[i];
                    long ofDay = h.StartAt - h.Night * 1440L;
                    if (ofDay < ThreatState.HordeEarliest || ofDay > ThreatState.HordeEarliest + ThreatState.HordeWindowMinutes) return false;
                    if (h.Waves != l.HordeWaves[i] || h.Wave != h.Waves || h.Killed != h.Total || h.Remaining != 0 || h.Contacts < h.Waves) return false;
                    if (Enumerable.Range(0, catalog.Infected.Count).Sum(h.KilledOf) != h.Total) return false;
                }

                return t.TotalWaves == l.Hordes.Sum(h => h.Waves) && t.TotalHordeInfected == l.Hordes.Sum(h => h.Total) && t.Hordes.Count == Math.Min(ThreatState.MaxHordes, l.Hordes.Count);
            }

            report.Check("FASES: la amenaza pasa por sus cinco fases en los días que fija el catálogo, con parte prioritario de la Sección",
                lo.StageDays.SequenceEqual(expectedStageDays) && la.StageDays.SequenceEqual(expectedStageDays) && tOpen.TotalStageChanges == expectedStageDays.Count
                && tAlert.Stage.Id == catalog.StageForDay(ThreatDays - 1).Id && alert.Log.FindLatestContaining("LA AMENAZA SOBRE EL PERÍMETRO PASA A FASE").IsValid);
            report.Check("COMPOSICIÓN: cada fase trae solo sus clases, cada vez menos caminantes y acorazados en la ofensiva; todo contacto con su clase",
                Shares(lo) && Shares(la) && catalog.Infected.Sum(i => tOpen.KilledOf(i)) == pOpen.TotalInfected && catalog.Infected.Sum(i => tAlert.KilledOf(i)) == pAlert.TotalInfected);
            report.Check("PICOS: anunciados con el preaviso de la Sección (1 h; 3 h con dos puestos de escucha), con al menos el doble de contactos por hora en el sector del pico",
                lo.Peaks.Count >= 4 && la.Peaks.Count >= 4 && lo.PeakLeads.All(x => x == 60) && la.PeakLeads.All(x => x == 180) && peakRate > 2 * baseRate
                && open.Context.Counters.Get(CombatCounters.Peaks) == tOpen.TotalPeaks && alert.Context.Counters.Get(CombatCounters.Peaks) == tAlert.TotalPeaks);
            report.Check("HORDAS: decididas a las 1800 en las noches que fija el catálogo y anunciadas con 2 h de preaviso (4 h con los puestos de escucha)",
                Nights(tOpen, lo) && Nights(tAlert, la) && lo.HordeLeads.All(x => x == 120) && la.HordeLeads.All(x => x == 240)
                && open.Context.Counters.Get(CombatCounters.Hordes) == tOpen.TotalHordes && alert.Context.Counters.Get(CombatCounters.Waves) == tAlert.TotalWaves);
            report.Check("OLEADAS: primer contacto entre las 2200 y la 0100, todas las oleadas de la fase, toda la horda llega a los accesos y queda archivada",
                HordesSound(lo, tOpen) && HordesSound(la, tAlert) && alert.Log.FindLatestContaining("HORDA RECHAZADA TRAS").IsValid);
            // 0.0.58: con la moral, cinco hordas por campaña dan una muestra corta (las bajas en horda oscilan entre 15 y 29
            // en SIN PLAN según la trayectoria): la saturación se mide con las dos campañas juntas.
            int oc = lo.Hordes.Sum(h => h.Contacts) + la.Hordes.Sum(h => h.Contacts), ocas = lo.Hordes.Sum(h => h.Casualties) + la.Hordes.Sum(h => h.Casualties);
            GarrisonState go = open.Context.Services.Get<GarrisonState>(), ga = alert.Context.Services.Get<GarrisonState>();
            double hordeRate = oc > 0 ? (double)ocas / oc : 0;
            double ordinaryRate = (double)(go.TotalKilled + go.TotalWounded + go.TotalEvacuated + ga.TotalKilled + ga.TotalWounded + ga.TotalEvacuated - ocas)
                / Math.Max(1, pOpen.TotalContacts + pAlert.TotalContacts - oc);
            report.Check("SATURACIÓN: los grupos de horda, concentrados sobre los accesos débiles, causan más bajas por contacto que los contactos ordinarios (las dos campañas)",
                hordeRate > ordinaryRate && ocas > 0);
            report.Check("PLAN DE ALERTA: con el plan, cada preaviso eleva el sector amenazado a postura reforzada y la restituye al cesar; sin plan, ninguna elevación",
                tOpen.TotalRaised == 0 && la.PlanSet && la.PeakRaised.All(x => x) && la.HordeRaised.All(x => x) && tAlert.TotalRaised > 0
                && tAlert.TotalRaised <= la.Peaks.Count + la.Hordes.Count + (tAlert.Peak != null ? 1 : 0) + (tAlert.Horde != null ? 1 : 0)
                && pAlert.Sectors.All(s => tAlert.RaisedOn(s) || s.Posture == SectorPosture.Normal) && pOpen.Sectors.All(s => s.Posture == SectorPosture.Normal));
            report.Check("PANEL INTELIGENCIA Y AMENAZA: fase, composición, picos, hordas, preaviso, plan, totales, abatidos por clase, registro y archivo de hordas",
                panel.Visible && panel.StageText.StartsWith("FASE " + catalog.ThreatStages.Count + " DE " + catalog.ThreatStages.Count, StringComparison.Ordinal)
                && panel.WarningText.StartsWith("PREAVISO DE LA SECCIÓN: PICOS 3 H · HORDAS 4 H", StringComparison.Ordinal) && panel.Plan == AlertPlan.Reinforced
                && panel.Reports.Count == ThreatState.MaxReports && panel.Hordes.Count == tAlert.Hordes.Count && panel.KillsText.Contains(armored.Name + " ")
                && sitrep.Contains(". AMENAZA: FASE " + catalog.ThreatStages.Count + " DE " + catalog.ThreatStages.Count));
            report.Check("AMENAZA: gemela guardada a mitad de una horda, idéntica hasta el final",
                reloadMatches && alert.ComputeStateHash() == twin.ComputeStateHash());

            long measured = tps * 1440L;
            var watchModel = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) new PerimeterModel().Refresh(twin);
            watchModel.Stop();
            double msRefresh = watchModel.Elapsed.TotalMilliseconds / 20;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            twin.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE EN OFENSIVA GENERAL: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture)
                + " B/CICLO · REFRESCO COMPLETO DE LA PESTAÑA " + msRefresh.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
            report.Check("AMENAZA: coste estable (< 40 µs y < 128 B por ciclo; refresco completo de la pestaña < 10 ms)", usPerTick < 40 && bytesPerTick < 128 && msRefresh < 10);
            open.Dispose();
            alert.Dispose();
            twin.Dispose();
        }

        /// <summary>Registra cambios de fase, picos y hordas de una columna tras cada minuto.</summary>
        private static void Observe(GameManager g, ThreatLedger l)
        {
            ThreatState t = g.Context.Services.Get<ThreatState>();
            if (!t.Active || t.Stage == null) return;
            if (t.Stage.Id != l.Stage)
            {
                if (l.Stage.Length > 0) l.StageDays.Add(t.Day);
                Snapshot(t, l);
                l.Stage = t.Stage.Id;
            }

            if (t.Peak != l.Peak)
            {
                if (l.Peak != null) l.Peaks.Add(l.Peak);
                l.Peak = t.Peak;
                if (t.Peak != null)
                {
                    l.PeakLeads.Add(t.Peak.StartAt - t.Peak.WarnAt);
                    l.PeakRaised.Add(t.Plan == AlertPlan.Off || t.Peak.Sector.Posture >= ThreatState.PostureOf(t.Plan));
                }
            }

            if (t.Horde != l.Horde)
            {
                if (l.Horde != null) l.Hordes.Add(l.Horde);
                l.Horde = t.Horde;
                if (t.Horde != null)
                {
                    l.HordeWaves.Add(t.Stage.HordeWaves);
                    l.HordeLeads.Add(t.Horde.StartAt - t.Horde.WarnAt);
                }
            }

            if (t.Horde != null && t.Horde.Warned && l.HordeRaised.Count < l.HordeWaves.Count)
                l.HordeRaised.Add(t.Plan == AlertPlan.Off || t.Horde.Sector.Posture >= ThreatState.PostureOf(t.Plan));
        }

        /// <summary>Contactos por clase de la fase que se cierra (diferencia con la instantánea anterior).</summary>
        private static void Snapshot(ThreatState t, ThreatLedger l)
        {
            int n = t.Catalog.Infected.Count;
            var now = new int[n];
            for (int i = 0; i < n; i++) now[i] = t.KilledOf(t.Catalog.Infected[i]);
            l.StageContacts.Add(now);
            l.StageIds.Add(t.Stage.Id);
        }

        /// <summary>Cierra la última fase y convierte las instantáneas acumuladas en contactos por fase.</summary>
        private static void Close(GameManager g, ThreatLedger l)
        {
            ThreatState t = g.Context.Services.Get<ThreatState>();
            int n = t.Catalog.Infected.Count;
            var end = new int[n];
            for (int i = 0; i < n; i++) end[i] = t.KilledOf(t.Catalog.Infected[i]);
            var marks = new List<int[]>(l.StageContacts) { end };
            l.StageContacts.Clear();
            for (int k = 0; k + 1 < marks.Count; k++)
            {
                var d = new int[n];
                for (int i = 0; i < n; i++) d[i] = marks[k + 1][i] - marks[k][i];
                l.StageContacts.Add(d);
            }

            if (l.Peak != null && t.Peak == null) l.Peaks.Add(l.Peak);
        }

        /// <summary>
        /// Minuto 1: centro de rutas y enlace con los sectores. Columna de alerta: en el minuto 3 pone
        /// en vigor el plan de alerta y desde el 4 recibe el material de un nivel de puestos de escucha
        /// por minuto y lo compra.
        /// </summary>
        private static void ThreatActionsOf(GameManager g, int minute, bool alert, ThreatLedger ledger)
        {
            if (minute == 1)
            {
                UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently(PerimeterState.Unlock);
                return;
            }

            if (!alert || !g.Context.Services.Get<PerimeterState>().Active) return;
            if (minute == 3)
            {
                g.Enqueue(new SetAlertPlanCommand(AlertPlan.Reinforced));
                ledger.PlanSet = true;
                return;
            }

            int step = minute - 4;
            if (step < 0 || step >= ListeningUpgrades.Length) return;
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            UpgradeState upgrades = g.Context.Services.Get<UpgradeState>();
            ItemBundle cost = upgrades.Evaluate(ListeningUpgrades[step], eco.Base).Cost;
            Deliver(eco, ledger.Material, cost);
            g.Enqueue(new PurchaseUpgradeCommand(ListeningUpgrades[step]));
            ledger.Upgrades++;
        }
    }
}
