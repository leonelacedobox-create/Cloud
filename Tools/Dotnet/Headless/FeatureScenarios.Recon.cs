using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Recon;
using Retaguardia.Combat.Threat;
using Retaguardia.Core;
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
        private const int ReconDays = 13;
        private const int ReconMotorHour = 13;
        private const double ReconRations = 60;
        private const double ReconFuel = 25;

        private static readonly string[] ReconUpgrades = { "upg.front.recon", "upg.front.recon" };

        /// <summary>Una horda vista por la línea: su preaviso natural, el que tuvo y lo que hizo la sección.</summary>
        private sealed class ReconHordeProbe
        {
            public int Night;
            public string Sector = string.Empty;
            public long StartAt, Natural, InitialWarn, WarnAt = -1;
            public double Applied;
            public bool Detected;
        }

        /// <summary>Lo que se mide de una línea del escenario de reconocimiento.</summary>
        private sealed class ReconLedger
        {
            public bool Orders;
            public int Upgrades, Plans, Motor, MotorDenied;
            public readonly PerimeterModel Panel = new PerimeterModel();
            public readonly HashSet<int> Seen = new HashSet<int>();
            public readonly double[] Before = new double[8];
            public readonly Dictionary<int, ReconHordeProbe> Hordes = new Dictionary<int, ReconHordeProbe>();
            public int Launches, AutoLaunches, PlanFaults, EffectFaults, SourceFaults, DriftFaults, WarnFaults, MaxOut, Refreshes, ReadOnlyBreaks, PanelFaults;
            public int ActivatedAt = -1, TeamsAtEnd;
            public long LastDetected;
            public readonly List<string> Notes = new List<string>();
        }

        /// <summary>
        /// 0.0.67: inteligencia y reconocimiento en flujo real. Tres líneas con la misma semilla, la misma amenaza natural,
        /// las mismas autorizaciones y el mismo abasto diario durante trece días, del enlace a la fase sostenida.
        /// RECONOCIMIENTO compra en la primera hora los dos equipos adicionales, pone plan de patrulla nocturna de escucha
        /// sobre los seis sectores y ordena cada día a las 1300 una patrulla motorizada sobre el sector peor conocido;
        /// CONTROL no da ninguna orden; la gemela sigue a RECONOCIMIENTO y se guarda y carga de noche con patrullas fuera.
        /// Comprueba la entrada en servicio, el plan (a la hora en punto, en su ventana, con la información por debajo del
        /// umbral y el sector sin misión), la fuente de cada sector frente a la información aplicada, el preaviso de cada
        /// horda calculado con ella, el preaviso ganado y las hordas descubiertas, las bajas de los equipos, la gemela, el
        /// panel de la pestaña FRENTE y el coste.
        /// </summary>
        private static void Recon(Report report, ulong seed)
        {
            GameManager r = Program.NoUpkeep(Program.CreateGame(seed));
            GameManager c = Program.NoUpkeep(Program.CreateGame(seed));
            GameManager twin = Program.NoUpkeep(Program.CreateGame(seed));
            foreach (GameManager g in new[] { r, c, twin })
            {
                g.Start();
                g.Step(1);
            }

            int tps = r.Config.TicksPerSecond;
            var lr = new ReconLedger { Orders = true };
            var lc = new ReconLedger();
            var lt = new ReconLedger { Orders = true };
            var ledgers = new Dictionary<GameManager, ReconLedger> { [r] = lr, [c] = lc, [twin] = lt };
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;
            for (int minute = 1; minute <= ReconDays * 1440; minute++)
            {
                foreach (GameManager g in new[] { r, c, twin })
                {
                    ReconLedger l = ledgers[g];
                    ReconActions(g, minute, l);
                    ReconBefore(g, l);
                    g.Step(tps);
                    ReconObserve(g, minute, l);
                }

                ReconState rt = twin.Context.Services.Get<ReconState>();
                if (!reloaded && minute >= 6 * 1440 && rt.Underway.Count >= 2 && rt.Intel.Any(i => i.Applied > 0))
                {
                    reloaded = true;
                    reloadMinute = minute;
                    reloadState = ThreatState.When(rt.Now) + " · " + string.Join(", ", rt.Underway.Select(m => m.Code + " SOBRE " + m.Target)) + " · " + rt.TotalMissions + " MISIONES · "
                        + rt.Intel.Count(i => i.Applied > 0) + " SECTORES CON INFORMACIÓN EN VIGOR";
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.NoUpkeep(Program.CreateGameUnstarted(cfg)), twin.Config);
                    ReconState restored = load.Game != null ? load.Game.Context.Services.Get<ReconState>() : null;
                    bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                    bool sameHash = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    bool sameRecon = restored != null && restored.Underway.Select(m => m.Code).SequenceEqual(rt.Underway.Select(m => m.Code))
                        && restored.Intel.Select(i => i.Applied).SequenceEqual(rt.Intel.Select(i => i.Applied)) && restored.TotalMissions == rt.TotalMissions
                        && restored.Intel.Select(i => i.Plan != null ? i.Plan.Id : string.Empty).SequenceEqual(rt.Intel.Select(i => i.Plan != null ? i.Plan.Id : string.Empty));
                    reloadMatches = loaded && sameHash && sameRecon;
                    if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA") + (sameRecon ? string.Empty : " · RECONOCIMIENTO DISTINTO");
                    ReconLedger keep = ledgers[twin];
                    twin.Dispose();
                    twin = load.Game;
                    ledgers[twin] = keep;
                }
            }

            bool twinEnd = twin != null && twin.ComputeStateHash() == r.ComputeStateHash();
            ReconState sr = r.Context.Services.Get<ReconState>(), sc = c.Context.Services.Get<ReconState>();
            ThreatState tr = r.Context.Services.Get<ThreatState>(), tc = c.Context.Services.Get<ThreatState>();
            lr.TeamsAtEnd = sr.Teams.Count;
            lc.TeamsAtEnd = sc.Teams.Count;

            Line(ReconState.Callsign + ": " + sr.Section.Teams + " EQUIPOS DE " + sr.Section.Men + " · INFORMACIÓN " + sr.Section.Validity + " H · AL MÁXIMO +" + ReconState.Number(sr.Section.HordeHours)
                 + " H DE PREAVISO Y +" + ReconState.Percent(sr.Section.Watch) + " DE VIGILANCIA · PLAN POR DEBAJO DEL " + ReconState.Percent(sr.Section.AutoBelow));
            foreach ((string name, ReconState s, ReconLedger l, ThreatState t) in new[] { ("RECONOCIMIENTO", sr, lr, tr), ("CONTROL", sc, lc, tc) })
            {
                int dead = s.TotalDead, wounded = s.TotalWounded;
                Line(name + ": " + s.Teams.Count + " EQUIPOS · MISIONES " + s.TotalMissions + " (" + s.TotalAuto + " POR PLAN) · CUMPLIDAS " + s.TotalCompleted + " · REPLEGADAS " + s.TotalWithdrawn
                     + " · CONTACTOS " + s.TotalContacts + " · BAJAS " + dead + " MUERTOS Y " + wounded + " HERIDOS · HORDAS " + t.TotalHordes + " · DESCUBIERTAS " + s.TotalDetected
                     + " · CON PREAVISO ADELANTADO " + s.TotalForewarned + " (" + ReconState.Span(s.TotalLeadMinutes) + ") · HASTA " + l.MaxOut + " EQUIPOS FUERA A LA VEZ");
                foreach (ReconHordeProbe h in l.Hordes.Values.OrderBy(h => h.Night))
                {
                    Line("   HORDA DEL DÍA " + (h.Night - t.LinkDay) + " SOBRE " + h.Sector + ": PRIMER CONTACTO " + ThreatState.Clock(h.StartAt) + " · PREAVISO NATURAL " + ThreatState.Clock(h.Natural)
                         + " · INFORMACIÓN A LAS 1800 " + ReconState.Percent(h.Applied) + " · ANUNCIADA A LAS " + (h.WarnAt >= 0 ? ThreatState.Clock(h.WarnAt) : "-")
                         + (h.Detected ? " (DESCUBIERTA POR LA PATRULLA)" : string.Empty) + " · PREAVISO " + ReconState.Span(h.WarnAt >= 0 ? h.StartAt - h.WarnAt : 0));
                }
            }

            Line("PATRULLAS MOTORIZADAS DE LAS " + ReconMotorHour + "00: " + lr.Motor + " ORDENADAS, " + lr.MotorDenied + " DENEGADAS");
            Line("GEMELA GUARDADA EN EL MIN " + reloadMinute + ": " + reloadState);
            ReconPanel p = lr.Panel.Recon;
            Line("PESTAÑA FRENTE: " + p.HeaderText + " · " + p.TotalsText);
            foreach (string s in sr.Journal.Take(3).Select(j => ThreatState.When(j.Minute) + " " + j.Text)) Line("   " + s);
            if (lr.Notes.Count + lc.Notes.Count + lt.Notes.Count > 0) Line("INCIDENCIAS: " + string.Join(" | ", lr.Notes.Concat(lc.Notes).Concat(lt.Notes).Take(6)));

            List<ReconHordeProbe> hr = lr.Hordes.Values.Where(h => h.WarnAt >= 0).ToList(), hc = lc.Hordes.Values.Where(h => h.WarnAt >= 0).ToList();
            double leadR = hr.Count > 0 ? hr.Average(h => h.StartAt - h.WarnAt) : 0, leadC = hc.Count > 0 ? hc.Average(h => h.StartAt - h.WarnAt) : 0;
            long gainedR = hr.Sum(h => Math.Max(0, h.Natural - h.WarnAt));
            int casualties = sr.Teams.Sum(t => t.Casualties);
            Line("PREAVISO MEDIO ANTES DEL PRIMER CONTACTO: RECONOCIMIENTO " + ReconState.Span((long)Math.Round(leadR)) + " · CONTROL " + ReconState.Span((long)Math.Round(leadC)));

            report.Check("SECCIÓN: entra en servicio con el enlace en cada línea con dos equipos; RECONOCIMIENTO llega a cuatro con las dos mejoras",
                lr.ActivatedAt >= 0 && lc.ActivatedAt >= 0 && lr.ActivatedAt == lc.ActivatedAt && lr.Upgrades == 2 && lr.TeamsAtEnd == 4 && lc.TeamsAtEnd == 2);
            report.Check("PLAN: cada salida por plan a la hora en punto, dentro de sus horas, con la información del sector por debajo del 30 % y sin otra misión sobre él",
                lr.AutoLaunches > 0 && lr.AutoLaunches == sr.TotalAuto && lr.PlanFaults == 0 && lr.Plans == 6 && lr.MaxOut <= 4 && lr.MaxOut >= 3);
            report.Check("INFORMACIÓN: cada minuto la fuente de cada sector es su información aplicada (preaviso y vigilancia) y ninguna otra; la aplicada sigue al valor con la hora",
                lr.EffectFaults + lc.EffectFaults + lt.EffectFaults == 0 && lr.SourceFaults + lc.SourceFaults + lt.SourceFaults == 0 && lr.DriftFaults + lt.DriftFaults == 0);
            report.Check("CONTROL: sin órdenes no sale ninguna misión, no rige ninguna fuente y cada horda se anuncia a su hora natural",
                sc.TotalMissions == 0 && sc.TotalForewarned == 0 && sc.TotalDetected == 0 && hc.Count >= 3 && hc.All(h => h.WarnAt == h.Natural));
            report.Check("PREAVISO: cada horda de RECONOCIMIENTO se anuncia con la información del sector a las 1800 o antes por la patrulla, nunca después de su hora natural; el ganado cuadra",
                hr.Count >= 3 && lr.WarnFaults == 0 && hr.All(h => h.WarnAt <= h.Natural) && sr.TotalForewarned >= 1 && sr.TotalLeadMinutes == gainedR
                && sr.TotalForewarned == hr.Count(h => h.Natural > h.WarnAt) && leadR > leadC);
            report.Check("PATRULLAS: contactos, bajas de los equipos repartidas entre muertos y heridos, y bajas de cada equipo iguales a las de la sección",
                sr.TotalMissions == sr.TotalCompleted + sr.TotalWithdrawn + sr.TotalRecalled + sr.Underway.Count + LostOf(sr) && casualties == sr.TotalDead + sr.TotalWounded
                && sr.TotalWithdrawn <= sr.TotalContacts && lr.Motor > 0);
            report.Check("RECONOCIMIENTO: gemela guardada de noche con patrullas fuera, idéntica hasta el final", reloaded && reloadMatches && twinEnd);
            report.Check("PESTAÑA FRENTE: sección, sectores, misiones y diario sin alterar la partida",
                lr.Refreshes > 0 && lr.ReadOnlyBreaks == 0 && lr.PanelFaults == 0 && p.Visible && p.Sectors.Count == 6 && p.Journal.Count > 0);

            // Coste: seis horas más de RECONOCIMIENTO con la sección en servicio.
            long measured = 6L * 60 * tps;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            r.Step(measured);
            watch.Stop();
            double us = watch.Elapsed.TotalMilliseconds * 1000.0 / measured, perCycle = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            var model = new PerimeterModel();
            var refresh = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) model.Refresh(r);
            refresh.Stop();
            double ms = refresh.Elapsed.TotalMilliseconds / 20;
            Line("COSTE CON LA SECCIÓN DE RECONOCIMIENTO: " + us.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + perCycle.ToString("0.0", CultureInfo.InvariantCulture)
                 + " B/CICLO · REFRESCO DE LA PESTAÑA " + ms.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
            report.Check("RECONOCIMIENTO: coste estable (< 50 µs y < 128 B por ciclo; refresco completo de la pestaña < 10 ms)", us < 50 && perCycle < 128 && ms < 10);
            r.Dispose();
            c.Dispose();
            twin?.Dispose();
        }

        private static int LostOf(ReconState s) => s.TotalMissions - s.TotalCompleted - s.TotalWithdrawn - s.TotalRecalled - s.Underway.Count;

        /// <summary>Autorizaciones, abasto diario y órdenes de la línea.</summary>
        private static void ReconActions(GameManager g, int minute, ReconLedger l)
        {
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            if (minute == 1)
            {
                UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently(PerimeterState.Unlock);
                unlocks.GrantSilently("unl.night.watch");
                return;
            }

            ReconState s = g.Context.Services.Get<ReconState>();
            if (minute % 1440 == 300)
            {
                eco.Base.Add(eco.Catalog.Require("res.rations"), ReconRations);
                eco.Base.Add(eco.Catalog.Require("res.fuel"), ReconFuel);
            }

            if (!l.Orders || !s.Active) return;
            int step = minute - 4;
            if (step >= 0 && step < ReconUpgrades.Length)
            {
                UpgradeState upgrades = g.Context.Services.Get<UpgradeState>();
                ItemBundle cost = upgrades.Evaluate(ReconUpgrades[step], eco.Base).Cost;
                for (int i = 0; i < cost.Count; i++) eco.Base.Add(cost[i].Item, cost[i].Amount);
                g.Enqueue(new PurchaseUpgradeCommand(ReconUpgrades[step]));
                l.Upgrades++;
                return;
            }

            if (minute == 7)
            {
                for (int i = 0; i < s.Perimeter.Sectors.Count; i++)
                {
                    g.Enqueue(new ReconPlanCommand(s.Perimeter.Sectors[i].Sector.Id, "rcn.listen"));
                    l.Plans++;
                }

                return;
            }

            if (s.Now % 1440 != ReconMotorHour * 60L) return;
            FrontSector target = null;
            double worst = double.MaxValue;
            for (int i = 0; i < s.Intel.Count; i++)
            {
                SectorIntel x = s.Intel[i];
                if (x.Sector.Fallen || s.On(x.Sector) != null) continue;
                double v = x.Value(s.Now, s.Section.Validity);
                if (v < worst - 1e-9)
                {
                    worst = v;
                    target = x.Sector;
                }
            }

            if (target == null) return;
            ReconDefinition motor = s.MissionOf("rcn.motor");
            string detail;
            ReconTeam team;
            if (s.Check(motor, target, g.Context.Services.Get<UnlockState>(), s.Now, out detail, out team) != ReconResult.Ok)
            {
                l.MotorDenied++;
                return;
            }

            g.Enqueue(new ReconMissionCommand("rcn.motor", target.Sector.Id));
            l.Motor++;
        }

        /// <summary>Valor de la información de cada sector antes del minuto.</summary>
        private static void ReconBefore(GameManager g, ReconLedger l)
        {
            ReconState s = g.Context.Services.Get<ReconState>();
            for (int i = 0; i < s.Intel.Count && i < l.Before.Length; i++) l.Before[i] = s.Intel[i].Value(s.Now, s.Section.Validity);
        }

        private static void ReconObserve(GameManager g, int minute, ReconLedger l)
        {
            ReconState s = g.Context.Services.Get<ReconState>();
            if (!s.Active) return;
            if (l.ActivatedAt < 0) l.ActivatedAt = minute;
            long now = s.Now;
            ReconDefinition sec = s.Section;

            // Salidas nuevas: las del plan, a la hora en punto, en su ventana y con la información por debajo del umbral.
            for (int i = 0; i < s.Underway.Count; i++)
            {
                ReconMission m = s.Underway[i];
                if (!l.Seen.Add(m.Serial)) continue;
                l.Launches++;
                if (!m.Auto) continue;
                l.AutoLaunches++;
                int index = m.Sector != null ? m.Sector.Index : -1;
                SectorIntel x = index >= 0 ? s.Intel[index] : null;
                bool ok = m.StartAt % 60 == 0 && m.Definition.Allows((int)(m.StartAt % 1440 / 60)) && x != null && x.Plan == m.Definition && l.Before[index] < sec.AutoBelow
                          && s.Underway.Count(o => o.Sector == m.Sector) == 1;
                if (!ok)
                {
                    l.PlanFaults++;
                    if (l.Notes.Count < 6) l.Notes.Add("SALIDA POR PLAN IRREGULAR: " + m.Code + " A LAS " + ThreatState.Clock(m.StartAt));
                }
            }

            int outNow = s.TeamsOut;
            if (outNow > l.MaxOut) l.MaxOut = outNow;

            // Fuentes: la información aplicada de cada sector, nada más.
            for (int i = 0; i < s.Intel.Count; i++)
            {
                SectorIntel x = s.Intel[i];
                FrontSector f = x.Sector;
                double warn = g.Context.Modifiers.Apply(f.WarningStat, 0), watch = g.Context.Modifiers.Factor(f.WatchStat);
                if (Math.Abs(warn - x.Applied * sec.HordeHours) > 1e-9 || Math.Abs(watch - (1 + x.Applied * sec.Watch)) > 1e-9) l.EffectFaults++;
                if (g.Context.Modifiers.HasSource(ReconState.SourcePrefix + f.Sector.Id) != x.Applied > 0) l.SourceFaults++;
                if (Math.Abs(x.Applied - x.Value(now, sec.Validity)) > 0.05) l.DriftFaults++;
            }

            // Hordas: el preaviso calculado con la información del sector y, si la patrulla la descubre, el adelanto.
            ThreatState t = s.Threat;
            Horde h = t.Horde;
            if (h != null)
            {
                ReconHordeProbe p;
                if (!l.Hordes.TryGetValue(h.Night, out p))
                {
                    long created = h.Night * 1440L + ThreatState.HordeHour * 60L;
                    SectorIntel x = s.IntelOf(h.Sector);
                    p = new ReconHordeProbe
                    {
                        Night = h.Night,
                        Sector = h.Sector.Callsign,
                        StartAt = h.StartAt,
                        Natural = Math.Max(created, h.StartAt - (long)Math.Round(t.HordeWarning * 60)),
                        InitialWarn = h.WarnAt,
                        Applied = x.Applied,
                    };
                    long expected = Math.Max(created, h.StartAt - (long)Math.Round((t.HordeWarning + x.Applied * sec.HordeHours) * 60));
                    if (!h.Warned && expected != h.WarnAt && !(s.TotalDetected > l.LastDetected))
                    {
                        l.WarnFaults++;
                        if (l.Notes.Count < 6) l.Notes.Add("PREAVISO DE " + p.Sector + " A LAS " + ThreatState.Clock(h.WarnAt) + " EN VEZ DE " + ThreatState.Clock(expected));
                    }

                    l.Hordes[h.Night] = p;
                }

                if (h.Warned && p.WarnAt < 0)
                {
                    p.WarnAt = h.WarnAt;
                    p.Detected = s.TotalDetected > l.LastDetected;
                }
            }

            l.LastDetected = s.TotalDetected;

            // Pestaña FRENTE de la línea con órdenes, cada hora: solo lee.
            if (l.Orders && minute % 60 == 30)
            {
                ulong before = g.ComputeStateHash();
                l.Panel.Refresh(g);
                l.Refreshes++;
                if (g.ComputeStateHash() != before) l.ReadOnlyBreaks++;
                ReconPanel p = l.Panel.Recon;
                if (!p.Visible || p.Sectors.Count != s.Intel.Count || p.Missions.Count != s.Underway.Count || p.Teams.Count != s.Teams.Count) l.PanelFaults++;
            }
        }
    }
}
