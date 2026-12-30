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
using Retaguardia.Economy.Personnel;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Combat.Fatigue;
using Retaguardia.Combat.Morale;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Presentation;
using Retaguardia.Progression.Research;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int RchDays = 14;
        private const int RchRefill = 360;
        private const int RchSupplyMinute = 300;
        private const int RchTwinSave = 5 * 1440 + 610;
        private static readonly string[] RchMaterial = { "res.parts", "res.chemicals", "res.scrap" };
        private static readonly double[] RchSupply = { 40, 160, 400 };

        /// <summary>Actividad diaria simulada de industria y convoyes (igual en las dos campañas): contador y cifra.</summary>
        private static readonly (string Counter, double PerDay)[] RchActivity =
        {
            ("prod.cycles.manual", 8), ("prod.cycles.auto", 60), ("prod.rounds", 2500), ("ind.power.fuel.burned", 40),
            ("log.convoys.km", 120), ("log.convoys.completed", 3), ("log.convoys.dispatched", 4),
        };

        /// <summary>Lo que se mide de cada campaña del escenario de investigación.</summary>
        private sealed class ResearchLedger
        {
            public readonly bool Study;
            public readonly ResearchModel Tab = new ResearchModel();
            public int Hours, StudyFaults, MeasureFaults, QueueFaults, IdleFaults, Refreshes, ReadOnlyBreaks, Purchases;
            public int Opened, OpenedLastHour;
            public bool IntroSeen;
            public bool Prioritized, PriorityKept, Cancelled, RefundFull, Reopened;
            public string PriorityFile = string.Empty, PriorityWaiting = string.Empty, CancelFile = string.Empty;
            public double PriorityHours, RefundLost;
            public double Expected;
            public readonly Dictionary<string, long> AvailableAt = new Dictionary<string, long>(StringComparer.Ordinal);
            public readonly Dictionary<string, int> AvailableHours = new Dictionary<string, int>(StringComparer.Ordinal);
            public CancelResearchCommand Cancel;
            public readonly List<string> Order = new List<string>();

            public ResearchLedger(bool study)
            {
                Study = study;
            }
        }

        /// <summary>
        /// 0.0.59: Sección Técnica de Investigación. Dos campañas de 14 días con la misma semilla, el frente enlazado,
        /// amenaza natural, puestos abastecidos cada 6 h y el mismo suministro diario de material en Base Central:
        /// CONTROL (sin órdenes a la sección) y ESTUDIO (el mando abre cada expediente disponible en cuanto puede,
        /// compra las salas de análisis, prioriza y anula una vez). Una gemela de ESTUDIO se guarda y carga el día 5.
        /// Comprueba las pruebas reunidas en la campaña, los avisos, la apertura con su material, el estudio hora a
        /// hora al ritmo de la sección, el cierre con sus medidas en vigor, la cola, el parte diario, la pestaña
        /// INVESTIGACIÓN, la gemela y el coste.
        /// </summary>
        private static void Research(Report report, ulong seed)
        {
            var games = new[] { Program.CreateGame(seed), Program.CreateGame(seed) };
            var ledgers = new Dictionary<GameManager, ResearchLedger>();
            for (int k = 0; k < games.Length; k++)
            {
                games[k].Start();
                ledgers[games[k]] = new ResearchLedger(k == 1);
            }

            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            ledgers[twin] = new ResearchLedger(true);
            int tps = games[0].Config.TicksPerSecond;
            bool reloadMatches = false;
            string reloadState = string.Empty;
            for (int minute = 1; minute <= RchDays * 1440; minute++)
            {
                for (int k = 0; k < games.Length; k++) ResearchMinute(games[k], minute, ledgers[games[k]], tps, k == 1);
                ResearchMinute(twin, minute, ledgers[twin], tps, false);
                if (minute != RchTwinSave) continue;
                ResearchState ts = twin.Context.Services.Get<ResearchState>();
                reloadState = ts.TotalClosed + " CERRADOS · " + ts.Queue.Count + " EN COLA · " + ResearchState.Number(ts.TotalStudied) + " H DE ESTUDIO";
                var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                saves.Save(twin, SaveReason.Manual);
                LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                ResearchState b = loaded ? load.Game.Context.Services.Get<ResearchState>() : null;
                bool same = b != null && b.Started && b.TotalClosed == ts.TotalClosed && b.Queue.Select(f => f.Id).SequenceEqual(ts.Queue.Select(f => f.Id))
                            && ts.Files.All(f => Math.Abs(b.Find(f.Id).Progress - f.Progress) < 1e-12 && b.Find(f.Id).Closed == f.Closed)
                            && ts.Files.Where(f => f.Closed).All(f => load.Game.Context.Modifiers.HasSource(ResearchState.Source(f.Definition)));
                bool sameHash = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                reloadMatches = loaded && sameHash && same;
                if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA") + (same ? string.Empty : " · EXPEDIENTES DISTINTOS");
                ResearchLedger lt = ledgers[twin];
                ledgers.Remove(twin);
                twin.Dispose();
                twin = load.Game;
                ledgers[twin] = lt;
            }

            bool twinSame = twin.ComputeStateHash() == games[1].ComputeStateHash();
            ResearchLedger lc = ledgers[games[0]], ls = ledgers[games[1]];
            ResearchState sc = games[0].Context.Services.Get<ResearchState>(), ss = games[1].Context.Services.Get<ResearchState>();
            foreach (GameManager g in games)
            {
                ResearchLedger l = ledgers[g];
                ResearchState s = g.Context.Services.Get<ResearchState>();
                Line((l.Study ? "ESTUDIO: " : "CONTROL: ") + s.TotalOpened + " ABIERTOS · " + s.TotalClosed + " CERRADOS · " + s.TotalCancelled + " ANULADOS · " + ResearchState.Number(s.TotalStudied)
                     + " H DE ESTUDIO · " + ResearchState.Number(s.IdleHours) + " H SIN EXPEDIENTE · " + s.Analysts + " ANALISTAS · " + s.CountOf(ResearchStatus.Available) + " DISPONIBLES · "
                     + s.CountOf(ResearchStatus.Gathering) + " SIN PRUEBAS · " + s.CountOf(ResearchStatus.Locked) + " BLOQUEADOS");
            }

            Line("ORDEN DE CIERRE: " + string.Join(", ", ss.Files.Where(f => f.Closed).OrderBy(f => f.ClosedAt).Select(f => f.Code + " " + RearPersonnelState.When(f.ClosedAt))));
            Line("ÚLTIMO PARTE (ESTUDIO): " + (ss.Reports.Count > 0 ? ss.Reports[0].Text : "NINGUNO"));
            Line("PESTAÑA INVESTIGACIÓN: " + ls.Tab.OfficeText + " · " + ls.Tab.SummaryText);
            Line("   " + ls.Tab.StudyTitle + " · " + ls.Tab.StudyText);
            foreach (string m in ls.Tab.Measures.Take(6)) Line("   " + m);
            Line("GEMELA DE ESTUDIO GUARDADA Y CARGADA EN EL MIN " + RchTwinSave + ": " + reloadState);
            MoraleState mc = games[0].Context.Services.Get<MoraleState>(), ms = games[1].Context.Services.Get<MoraleState>();
            RearPersonnelState rc = games[0].Context.Services.Get<RearPersonnelState>(), rs = games[1].Context.Services.Get<RearPersonnelState>();
            double moraleGain = ms.Bonus - mc.Bonus;
            int allotmentGain = rs.Allotment - rc.Allotment;
            Line("EFECTOS FRENTE A CONTROL: MORAL " + ResearchState.Number(moraleGain) + " PUNTOS · CUPO DE RACIONES +" + allotmentGain + " · VIGILANCIA ×"
                 + (games[1].Context.Modifiers.Factor(StatKeys.CombatWatch) / games[0].Context.Modifiers.Factor(StatKeys.CombatWatch)).ToString("0.###", CultureInfo.InvariantCulture)
                 + " · " + ls.Purchases + " SALAS DE ANÁLISIS · PRIORIDAD " + (ls.PriorityKept ? "CONFORME" : "NO CONFORME") + " · ANULACIÓN " + (ls.RefundFull ? "CONFORME" : "NO CONFORME") + " (" + F(ls.RefundLost) + " SIN CABIDA)");

            report.Check("INVESTIGACIÓN: sección constituida con 2 analistas y parte de constitución en las dos campañas", lc.IntroSeen && ls.IntroSeen);
            report.Check("PRUEBAS: los contadores de la campaña habilitan los expedientes; sin órdenes, el primer escalón queda disponible y el resto bloqueado",
                sc.Files.Where(f => f.Definition.Tier == 1).All(f => sc.StatusOf(f) == ResearchStatus.Available && lc.AvailableAt.ContainsKey(f.Id))
                && sc.Files.Where(f => f.Definition.Tier > 1).All(f => sc.StatusOf(f) == ResearchStatus.Locked) && sc.TotalOpened == 0);
            report.Check("AVISOS: todo expediente que sigue disponible una hora tiene su aviso, y ninguno sin pruebas ni requisitos lo tiene",
                games.All(g => g.Context.Services.Get<ResearchState>().Files.All(f => (!f.Announced || ledgers[g].AvailableAt.ContainsKey(f.Id))
                                                                                     && (!ledgers[g].AvailableHours.TryGetValue(f.Id, out int h) || h < 2 || f.Announced)))
                && sc.Files.Count(f => f.Announced) == 4);
            report.Check("ESTUDIO: cada hora de las dos campañas la sección dedica a la cola su ritmo exacto (analistas × velocidad × moral de la retaguardia)",
                ledgers.Values.All(l => l.StudyFaults == 0 && l.Hours == RchDays * 24) && Math.Abs(ss.TotalStudied + ss.IdleHours - ls.Expected) < 1e-6);
            report.Check("CIERRE: cada expediente cerrado tiene sus medidas en vigor como fuente propia y ningún otro, cada hora",
                ledgers.Values.All(l => l.MeasureFaults == 0) && !games[0].Context.Modifiers.Sources.Any(x => x.StartsWith(ResearchState.SourcePrefix, StringComparison.Ordinal)));
            report.Check("ESTUDIO: abriendo lo disponible y con las salas de análisis compradas, la sección cierra los 16 expedientes en " + RchDays + " días",
                ss.TotalClosed == ss.Files.Count && ls.Purchases >= 2 && ss.Analysts == ss.Office.Analysts + ls.Purchases);
            report.Check("COLA: nunca más de 5 expedientes; tras cada apertura hay expediente en estudio a la hora siguiente",
                ledgers.Values.All(l => l.QueueFaults == 0 && l.IdleFaults == 0));
            report.Check("PRIORIZAR Y ANULAR: el expediente que espera conserva sus horas; la anulación sin empezar devuelve todo el material hasta la capacidad de Base Central y se vuelve a abrir",
                ls.Prioritized && ls.PriorityKept && ls.Cancelled && ls.RefundFull && ls.Reopened && ss.TotalCancelled == 1);
            report.Check("MEDIDAS EN LA CAMPAÑA: moral +7 en el frente y la retaguardia (INF-04 y SAN-03) y cupo de raciones +3 (SAN-02) frente a CONTROL",
                Math.Abs(moraleGain - 7) < 1e-9 && allotmentGain == 3);
            report.Check("PARTE DE LA SECCIÓN: uno cada día a las 0700 con ritmo, horas de estudio y expedientes", games.All(g => RchReports(g)));
            report.Check("PESTAÑA INVESTIGACIÓN: oficina, estudio, cola, ramas y medidas sin alterar la partida",
                ls.Refreshes > 0 && ls.ReadOnlyBreaks == 0 && ls.Tab.Visible && ls.Tab.Branches.Count == 4 && ls.Tab.Branches.Sum(b => b.Files.Count) == 16
                && ls.Tab.Measures.Count == ss.TotalClosed);
            report.Check("INVESTIGACIÓN: gemela de ESTUDIO guardada en el día 5, idéntica hasta el final", reloadMatches && twinSame);

            // Coste: la campaña ESTUDIO un día más, tras calentar.
            GameManager cost = games[1];
            cost.Step(1000);
            long measured = 6L * 60 * tps;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            cost.Step(measured);
            watch.Stop();
            double us = watch.Elapsed.TotalMilliseconds * 1000.0 / measured, perCycle = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            var model = new ResearchModel();
            var refresh = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) model.Refresh(cost);
            refresh.Stop();
            double ms2 = refresh.Elapsed.TotalMilliseconds / 20;
            Line("COSTE CON LA SECCIÓN TÉCNICA: " + us.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + perCycle.ToString("0.0", CultureInfo.InvariantCulture)
                 + " B/CICLO · REFRESCO DE LA PESTAÑA INVESTIGACIÓN " + ms2.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
            report.Check("INVESTIGACIÓN: coste estable (< 45 µs y < 128 B por ciclo; refresco de la pestaña < 10 ms)", us < 45 && perCycle < 128 && ms2 < 10);

            twin.Dispose();
            foreach (GameManager g in games) g.Dispose();
        }

        /// <summary>Un parte por día a las 0700, con su formato.</summary>
        private static bool RchReports(GameManager g)
        {
            ResearchState s = g.Context.Services.Get<ResearchState>();
            if (s.Reports.Count != Math.Min(ResearchState.MaxReports, RchDays)) return false;
            for (int i = 0; i < s.Reports.Count; i++)
            {
                ResearchReport r = s.Reports[i];
                if (r.Minute % 1440 != s.Office.ReportMinute || r.Day != (s.Now - s.Office.ReportMinute) / 1440 - i) return false;
                if (!r.Text.StartsWith("PARTE DE LA SECCIÓN TÉCNICA D+", StringComparison.Ordinal) || !r.Text.Contains(" H DE ESTUDIO POR HORA") || !r.Text.Contains("CERRADOS ")) return false;
            }

            return true;
        }

        /// <summary>
        /// Minuto 1: enlace del frente y de la dirección de producción. Cada 6 h, convoyes simulados que dejan cada
        /// puesto a 3 días de su gasto; a las 0500, suministro de material a Base Central. ESTUDIO: tras cada hora en
        /// punto el mando compra salas y abre lo que pueda. Se mide a cada hora.
        /// </summary>
        private static void ResearchMinute(GameManager g, int minute, ResearchLedger l, int tps, bool tabs)
        {
            ResearchState s = g.Context.Services.Get<ResearchState>();
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            if (minute == 1)
            {
                UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently(PerimeterState.Unlock);
                unlocks.GrantSilently("unl.directorate");
            }
            else if (minute == 2)
            {
                g.Enqueue(new SetRotationCommand(string.Empty, true));
            }

            if (minute % RchRefill == 0)
            {
                OutpostState outposts = g.Context.Services.Get<OutpostState>();
                if (outposts.Initialized)
                {
                    foreach (Outpost o in outposts.Outposts)
                    {
                        foreach (OutpostUpkeepLine line in o.Lines)
                        {
                            double target = Math.Ceiling(o.RateOf(line, 1) * OutpostState.InitialDays);
                            if (o.Stock.Get(line.Item) < target) o.Stock.SetAmount(line.Item, target);
                        }
                    }
                }
            }

            if (s.Now >= 0 && (s.Now + 1) % 1440 == RchSupplyMinute)
            {
                for (int i = 0; i < RchMaterial.Length; i++)
                {
                    ItemId item = eco.Catalog.Require(RchMaterial[i]);
                    if (eco.Base.Get(item) < RchSupply[i]) eco.Base.SetAmount(item, RchSupply[i]);
                }

                foreach (var a in RchActivity) g.Context.Counters.Add(a.Counter, a.PerDay);
            }

            double before = s.TotalStudied + s.IdleHours;
            double rate = s.Rate;
            double[] stock = l.Cancel != null ? RchMaterial.Select(m => eco.Base.Get(eco.Catalog.Require(m))).ToArray() : null;
            g.Step(tps);
            if (stock != null)
            {
                // Anulación sin empezar: en el minuto de la orden vuelve todo el material.
                ResearchFile c = s.Find(l.CancelFile);
                // Lo que no cabe en Base Central se pierde y se informa.
                double lost = 0;
                bool each = true;
                for (int i = 0; i < RchMaterial.Length; i++)
                {
                    ItemId item = eco.Catalog.Require(RchMaterial[i]);
                    double cost = c.Definition.Cost.AmountOf(item), fits = Math.Min(cost, eco.Base.Capacity(item) - stock[i]);
                    each &= Math.Abs(eco.Base.Get(item) - stock[i] - fits) < 1e-9;
                    lost += cost - fits;
                }

                l.RefundFull = l.Cancel.Result == ResearchResult.Ok && Math.Abs(l.Cancel.Refunded - 1) < 1e-12 && Math.Abs(l.Cancel.Lost - lost) < 1e-9 && each && !c.Open && c.Progress == 0
                               && (lost < 1e-9 || g.Log.FindLatestContaining("SIN CABIDA EN BASE CENTRAL").IsValid);
                l.RefundLost = lost;
                l.Cancel = null;
            }

            if (minute == 3) l.IntroSeen = s.Started && s.Analysts == 2 && g.Log.FindLatestContaining("SECCIÓN TÉCNICA DE INVESTIGACIÓN CONSTITUIDA").IsValid;
            long now = s.Now;
            if (now % 60 != 0) return;
            l.Hours++;
            double delta = s.TotalStudied + s.IdleHours - before;
            if (s.Started && Math.Abs(delta - rate) > 1e-9 && l.Hours > 1) l.StudyFaults++;
            l.Expected += rate;
            foreach (ResearchFile f in s.Files)
            {
                bool has = g.Context.Modifiers.HasSource(ResearchState.Source(f.Definition));
                if (has != f.Closed) l.MeasureFaults++;
                if (has && g.Context.Modifiers.GetSource(ResearchState.Source(f.Definition)).Count != f.Definition.Effects.Count) l.MeasureFaults++;
                if (s.StatusOf(f) != ResearchStatus.Available) continue;
                if (!l.AvailableAt.ContainsKey(f.Id)) l.AvailableAt[f.Id] = now;
                l.AvailableHours[f.Id] = l.AvailableHours.TryGetValue(f.Id, out int h) ? h + 1 : 1;
            }

            if (s.Queue.Count > s.QueueCapacity) l.QueueFaults++;
            if (!l.Study) return;
            if (s.Studying == null && l.OpenedLastHour > 0) l.IdleFaults++;
            l.OpenedLastHour = 0;

            // Prioridad: la hora siguiente, el que esperaba conserva sus horas.
            if (l.Prioritized && l.PriorityWaiting.Length > 0)
            {
                ResearchFile w = s.Find(l.PriorityWaiting);
                l.PriorityKept = s.Studying != null && s.Studying.Id == l.PriorityFile && Math.Abs(w.Progress - l.PriorityHours) < 1e-12 && w.Open;
                l.PriorityWaiting = string.Empty;
            }

            UpgradeState upgrades = g.Context.Services.Get<UpgradeState>();
            if (upgrades.Evaluate(ResearchModel.RoomUpgrade, eco.Base).CanPurchase)
            {
                g.Enqueue(new PurchaseUpgradeCommand(ResearchModel.RoomUpgrade));
                l.Purchases++;
                return;
            }

            if (!l.Prioritized && s.Queue.Count >= 2 && s.Studying.Progress > 1)
            {
                ResearchFile last = s.Queue[s.Queue.Count - 1];
                l.PriorityWaiting = s.Studying.Id;
                l.PriorityHours = s.Studying.Progress;
                l.PriorityFile = last.Id;
                l.Prioritized = true;
                g.Enqueue(new PrioritizeResearchCommand(last.Id));
                return;
            }

            if (!l.Cancelled && l.Prioritized && s.Queue.Count >= 2 && s.Queue[s.Queue.Count - 1].Progress == 0)
            {
                ResearchFile last = s.Queue[s.Queue.Count - 1];
                l.CancelFile = last.Id;
                l.Cancelled = true;
                l.Cancel = new CancelResearchCommand(last.Id);
                g.Enqueue(l.Cancel);
                return;
            }

            int room = s.QueueCapacity - s.Queue.Count;
            double[] left = RchMaterial.Select(m => eco.Base.Get(eco.Catalog.Require(m))).ToArray();
            foreach (ResearchFile f in s.Files)
            {
                if (room <= 0) break;
                if (s.CanOpen(f, out _) != ResearchResult.Ok) continue;
                bool fits = true;
                for (int i = 0; i < RchMaterial.Length; i++) fits &= left[i] + 1e-9 >= f.Definition.Cost.AmountOf(eco.Catalog.Require(RchMaterial[i]));
                if (!fits) continue;
                for (int i = 0; i < RchMaterial.Length; i++) left[i] -= f.Definition.Cost.AmountOf(eco.Catalog.Require(RchMaterial[i]));
                g.Enqueue(new OpenResearchCommand(f.Id));
                if (f.Id == l.CancelFile) l.Reopened = true;
                l.Order.Add(f.Code);
                l.Opened++;
                l.OpenedLastHour++;
                room--;
            }

            if (!tabs || now % 360 != 0) return;
            ulong hash = g.ComputeStateHash();
            l.Tab.Refresh(g);
            l.Refreshes++;
            if (g.ComputeStateHash() != hash) l.ReadOnlyBreaks++;
        }
    }
}
