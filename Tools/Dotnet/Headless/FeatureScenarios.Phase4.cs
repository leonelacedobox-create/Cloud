using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat.Alerts;
using Retaguardia.Combat.Evacuation;
using Retaguardia.Combat.Fatigue;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Operations;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int P4Days = 9;
        private const int P4RefillMinutes = 360;
        private static readonly string[] P4Starved = { "sec.industrial_zone", "sec.east_containment" };

        /// <summary>Lo que se mide de cada columna de la campaña de la fase 4.</summary>
        private sealed class Phase4Ledger
        {
            public readonly bool Staffed;
            public readonly PerimeterModel Front = new PerimeterModel();
            public readonly Dictionary<string, int> FallAt = new Dictionary<string, int>();
            public readonly Dictionary<string, long> FallNow = new Dictionary<string, long>();
            public readonly Dictionary<string, int> Mismatch = new Dictionary<string, int>();
            public readonly List<string> Faults = new List<string>();
            public int LostMinutes;
            public int ActiveAt = -1, Delegated = -1, Reports, ReportChecks;
            public long ActiveNow = -1, LastReport = -1, DelegatedNow = -1;
            public int Incoherent, AlertChecks, MaxIndex, Refreshes, ReadOnlyBreaks;
            public long Ticks;
            public double Micros, Bytes;
            public string FirstReport = string.Empty, Sitrep = string.Empty, Panel = string.Empty;

            public Phase4Ledger(bool staffed)
            {
                Staffed = staffed;
            }
        }

        /// <summary>
        /// 0.0.55, cierre de la fase 4: el frente consume, resiste, alerta y colapsa de forma coherente. Tres
        /// campañas de nueve días con la misma semilla y la amenaza natural; Base Central tiene combustible y
        /// repuestos y los puestos se reponen cada 6 h salvo ZI y CE, que viven de lo que tienen y se vienen
        /// abajo. JEFATURA delega en la Jefatura de Operaciones las cuatro competencias (dispositivo, fuerzas,
        /// obras y repliegue) y el mando no toca el frente; MANDO PASIVO no delega nada ni atiende sus
        /// propuestas; la gemela sigue a la JEFATURA y se guarda y carga en el día 5. Comprueba cada parte
        /// diario frente a la relación de bajas, el reloj de estados y las caídas; la coherencia de las alertas
        /// de estado con el estado de cada sector; la tensión y su valoración; que la Jefatura reduce el daño
        /// sin ordenar nunca una evacuación total; el panel, el parte de situación, la gemela y el coste.
        /// </summary>
        private static void Phase4Campaign(Report report, ulong seed)
        {
            GameManager staffed = Program.CreateGame(seed);
            GameManager passive = Program.CreateGame(seed);
            GameManager twin = Program.CreateGame(seed);
            foreach (GameManager g in new[] { staffed, passive, twin })
            {
                g.Start();
                g.Step(1);
            }

            var ledgers = new Dictionary<GameManager, Phase4Ledger> { [staffed] = new Phase4Ledger(true), [passive] = new Phase4Ledger(false), [twin] = new Phase4Ledger(true) };
            int tps = staffed.Config.TicksPerSecond;
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;
            for (int minute = 1; minute <= P4Days * 1440; minute++)
            {
                foreach (GameManager g in new[] { staffed, passive, twin }) Phase4Supply(g, minute, ledgers[g]);
                foreach (GameManager g in new[] { staffed, passive, twin })
                {
                    Phase4Ledger l = ledgers[g];
                    if (g == staffed && l.ActiveAt > 0)
                    {
                        long before = GC.GetAllocatedBytesForCurrentThread();
                        var watch = System.Diagnostics.Stopwatch.StartNew();
                        g.Step(tps);
                        watch.Stop();
                        l.Ticks += tps;
                        l.Micros += watch.Elapsed.TotalMilliseconds * 1000.0;
                        l.Bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                    }
                    else g.Step(tps);
                }

                foreach (GameManager g in new[] { staffed, passive, twin }) ObservePhase4(g, minute, ledgers[g]);

                if (!reloaded && minute == 4 * 1440 + 400)
                {
                    reloaded = true;
                    reloadMinute = minute;
                    FrontOperationsState ts = twin.Context.Services.Get<FrontOperationsState>();
                    reloadState = ts.SitrepClause() + " · " + ts.Reports.Count + " PARTES · " + ts.TotalMeasures + " MEDIDAS";
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                    bool sameHash = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    FrontOperationsState b = loaded ? load.Game.Context.Services.Get<FrontOperationsState>() : null;
                    bool sameOps = b != null && b.SitrepClause() == ts.SitrepClause() && b.Reports.Count == ts.Reports.Count && b.Proposals.Count == ts.Proposals.Count
                                   && b.TotalMeasures == ts.TotalMeasures && b.Index == ts.Index && b.Assessment == ts.Assessment;
                    reloadMatches = loaded && sameHash && sameOps;
                    if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA") + (sameOps ? string.Empty : " · JEFATURA DISTINTA");
                    Phase4Ledger lt = ledgers[twin];
                    ledgers.Remove(twin);
                    twin.Dispose();
                    twin = load.Game;
                    ledgers[twin] = lt;
                }
            }

            bool twinSame = reloaded && twin.ComputeStateHash() == staffed.ComputeStateHash();
            Phase4Ledger ls = ledgers[staffed], lp = ledgers[passive];
            FrontOperationsState os = staffed.Context.Services.Get<FrontOperationsState>(), op = passive.Context.Services.Get<FrontOperationsState>();
            var summary = new Dictionary<GameManager, string>();
            foreach (var row in new[] { ("JEFATURA", staffed), ("MANDO PASIVO", passive) })
            {
                GameManager g = row.Item2;
                Phase4Ledger l = ledgers[g];
                FrontOperationsState o = g.Context.Services.Get<FrontOperationsState>();
                GarrisonState garrison = g.Context.Services.Get<GarrisonState>();
                FatigueState fatigue = g.Context.Services.Get<FatigueState>();
                EvacuationState evac = g.Context.Services.Get<EvacuationState>();
                Line(row.Item1 + ": FRENTE " + o.AssessmentName(o.Assessment) + " (ÍNDICE " + o.Index + ", MÁXIMO " + l.MaxIndex + ") · "
                     + string.Join(" · ", Enumerable.Range(0, 4).Select(i => o.AssessmentName((FrontAssessment)i) + " " + GarrisonState.Minutes(o.MinutesIn((FrontAssessment)i)))));
                l.LostMinutes = l.FallAt.Values.Sum(m => P4Days * 1440 - m);
                Line("   " + GarrisonState.Minutes(l.LostMinutes) + " DE SECTOR PERDIDAS · CAÍDAS: " + (l.FallAt.Count == 0 ? "NINGUNA" : string.Join(", ", l.FallAt.Select(kv => kv.Key + " " + Minute(kv.Value)))) + " · BAJAS " + garrison.TotalKilled + " MUERTOS, "
                     + garrison.TotalWounded + " HERIDOS · " + fatigue.TotalCollapses + " BAJAS POR AGOTAMIENTO · " + fatigue.TotalReliefs + " RELEVOS · " + garrison.TotalFormed + " ESCUADRAS FORMADAS");
                Line("   JEFATURA: " + o.TotalMeasures + " MEDIDAS · " + o.TotalProposals + " PROPUESTAS (" + o.TotalApproved + " APROBADAS, " + o.TotalDeclined + " DESESTIMADAS, " + o.TotalLapsed + " SIN OBJETO) · "
                     + o.TotalRefused + " NO CURSADAS · " + o.TotalVetoes + " VETOS · " + o.TotalChanges + " CAMBIOS DE VALORACIÓN · " + o.TotalReports + " PARTES · EVACUACIONES " + evac.TotalOrdered
                     + " (" + evac.TotalCeded + " CESIONES) · " + string.Join(", ", Enumerable.Range(0, FrontOperationsState.MeasureCount).Select(m => FrontOperationsState.MeasureName((OperationsMeasure)m) + " " + o.MeasuresOf((OperationsMeasure)m))));
                Line("   PARTES COMPROBADOS: " + l.ReportChecks + " DE " + l.Reports + " · ALERTAS DE ESTADO: " + l.Incoherent + " INCOHERENCIAS EN " + l.AlertChecks + " COMPROBACIONES"
                     + (l.Faults.Count > 0 ? " · FALLOS: " + string.Join(" | ", l.Faults.Take(4)) : string.Empty));
                summary[g] = o.Reports.Count > 0 ? o.Reports[0].Text : string.Empty;
            }

            Line("PRIMER PARTE DIARIO (JEFATURA): " + ls.FirstReport);
            Line("ÚLTIMO PARTE DIARIO (JEFATURA): " + summary[staffed]);
            Line("ÚLTIMO PARTE DIARIO (MANDO PASIVO): " + summary[passive]);
            Line("CLÁUSULA DEL PARTE DE SITUACIÓN (MANDO PASIVO): " + lp.Sitrep);
            Line("PANEL (MANDO PASIVO): " + lp.Panel);
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);

            report.Check("FASE 4: el frente consume, resiste y colapsa: los sectores sin reponer caen en las dos columnas y la valoración pasa por TENSO o peor sin quedarse en él todo el tiempo",
                lp.FallAt.Count >= 1 && ls.FallAt.Count >= 1 && op.MinutesIn(FrontAssessment.Stable) > 0 && op.MinutesIn(FrontAssessment.Tense) + op.MinutesIn(FrontAssessment.Critical) + op.MinutesIn(FrontAssessment.Overrun) > 0
                && os.TotalChanges > 0 && op.TotalChanges > 0);
            report.Check("PARTES DIARIOS: cada parte cuadra con la relación de bajas, el reloj de estados de cada sector y las caídas de sus 24 h",
                ls.Reports >= P4Days - 1 && lp.Reports >= P4Days - 1 && ls.ReportChecks == ls.Reports && lp.ReportChecks == lp.Reports);
            report.Check("ALERTAS: cada sector en ÁMBAR, ROJO o CAÍDO lleva su alerta de estado al grado que le corresponde",
                ls.AlertChecks > 0 && ls.Incoherent == 0 && lp.Incoherent == 0);
            EvacuationState es = staffed.Context.Services.Get<EvacuationState>();
            int afterDelegation = os.Proposals.Count(p => p.RaisedAt > ls.DelegatedNow + 1 && p.Measure != OperationsMeasure.Evacuate);
            Line("JEFATURA DELEGADA EN EL MIN " + ls.Delegated + ": " + afterDelegation + " PROPUESTAS DE MEDIDAS DELEGADAS DESPUÉS · " + os.Proposals.Count(p => p.Measure == OperationsMeasure.Evacuate) + " PROPUESTAS DE EVACUACIÓN TOTAL AL MANDO");
            report.Check("JEFATURA: con las cuatro competencias delegadas toma medidas de dispositivo, fuerzas y obras y ya no propone al mando nada de lo delegado",
                os.MeasuresOf(OperationsMeasure.Posture) > 0 && os.MeasuresOf(OperationsMeasure.Rotation) + os.MeasuresOf(OperationsMeasure.Form) + os.MeasuresOf(OperationsMeasure.Replace) > 0
                && os.MeasuresOf(OperationsMeasure.Build) > 0 && afterDelegation == 0 && os.TotalApproved == 0);
            report.Check("JEFATURA: la evacuación total y la cesión quedan siempre en manos del mando: las propone, nunca las cursa",
                es.TotalCeded == 0 && es.History.All(h => h.Outcome != EvacuationOutcome.Ceded) && os.MeasuresOf(OperationsMeasure.Evacuate) == 0
                && os.Proposals.All(p => p.Measure != OperationsMeasure.Evacuate || p.Status != ProposalStatus.Approved));
            report.Check("MANDO PASIVO: la Jefatura propone y nada se cursa; las propuestas que dejan de proceder quedan sin objeto",
                op.TotalMeasures == 0 && op.TotalProposals > 0 && op.TotalApproved == 0 && op.TotalLapsed > 0 && op.OpenCount <= FrontOperationsState.OpenCap);
            GarrisonState gs = staffed.Context.Services.Get<GarrisonState>(), gp = passive.Context.Services.Get<GarrisonState>();
            int lossS = gs.TotalKilled + gs.TotalWounded + staffed.Context.Services.Get<FatigueState>().TotalCollapses;
            int lossP = gp.TotalKilled + gp.TotalWounded + passive.Context.Services.Get<FatigueState>().TotalCollapses;
            Line("BALANCE: JEFATURA " + lossS + " BAJAS (MUERTOS, HERIDOS Y AGOTAMIENTO) Y " + ls.FallAt.Count + " SECTORES PERDIDOS · MANDO PASIVO " + lossP + " BAJAS Y " + lp.FallAt.Count + " SECTORES PERDIDOS");
            report.Check("BALANCE: sin abastecimiento ZI y CE caen con cualquier mando; la Jefatura no pierde más sectores y conserva hombres (menos bajas en total y por agotamiento)",
                ls.FallAt.ContainsKey("ZI") && ls.FallAt.ContainsKey("CE") && lp.FallAt.ContainsKey("ZI") && lp.FallAt.ContainsKey("CE") && ls.FallAt.Count <= lp.FallAt.Count
                && lossS < lossP && staffed.Context.Services.Get<FatigueState>().TotalCollapses < passive.Context.Services.Get<FatigueState>().TotalCollapses);
            report.Check("PANEL Y PARTE DE SITUACIÓN: la cláusula de la Jefatura entra en el parte y el panel solo lee",
                lp.Sitrep.Contains("JEFATURA DE OPERACIONES: FRENTE") && lp.Refreshes > 0 && lp.ReadOnlyBreaks == 0 && ls.ReadOnlyBreaks == 0 && lp.Panel.Length > 0);
            report.Check("FASE 4: gemela guardada en el día 5, idéntica hasta el final", reloadMatches && twinSame);

            double us = ls.Ticks > 0 ? ls.Micros / ls.Ticks : 0, bytes = ls.Ticks > 0 ? ls.Bytes / ls.Ticks : 0;
            Line("COSTE DE LA CAMPAÑA (JEFATURA): " + us.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + bytes.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO EN " + ls.Ticks + " CICLOS");
            report.Check("FASE 4: coste de la campaña estable con todo el frente en marcha (< 150 µs y < 512 B por ciclo)", ls.Ticks > 0 && us < 150 && bytes < 512);
            PanelRefreshCheck(report, staffed, "FASE 4", false);
            staffed.Dispose();
            passive.Dispose();
            twin.Dispose();
        }


        /// <summary>Base Central con combustible y repuestos; todos los puestos repuestos cada 6 h salvo ZI y CE. La JEFATURA delega todo al entrar en servicio.</summary>
        private static void Phase4Supply(GameManager g, int minute, Phase4Ledger l)
        {
            if (minute == 1)
            {
                UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently(PerimeterState.Unlock);
                return;
            }

            FrontOperationsState ops = g.Context.Services.Get<FrontOperationsState>();
            if (l.Staffed && l.Delegated < 0 && ops.Active)
            {
                l.Delegated = minute;
                l.DelegatedNow = ops.Now;
                for (int i = 0; i < FrontOperationsState.DelegationCount; i++) g.Enqueue(new SetFrontDelegationCommand((FrontDelegation)i, true));
            }

            if (minute % P4RefillMinutes != 0) return;
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            foreach (var (key, level) in new[] { ("res.fuel", 360.0), ("res.parts", 96.0), ("res.scrap", 480.0) })
            {
                ItemId item = eco.Catalog.Require(key);
                if (eco.Base.Get(item) < level) eco.Base.SetAmount(item, Math.Min(level, eco.Base.Ceiling(item)));
            }

            OutpostState outposts = g.Context.Services.Get<OutpostState>();
            if (!outposts.Initialized) return;
            foreach (Outpost o in outposts.Outposts)
            {
                if (o.Fallen || Array.IndexOf(P4Starved, o.Sector.Id) >= 0) continue;
                foreach (OutpostUpkeepLine line in o.Lines)
                {
                    double target = Math.Ceiling(o.RateOf(line, 1) * OutpostState.InitialDays);
                    if (o.Stock.Get(line.Item) < target) o.Stock.SetAmount(line.Item, target);
                }
            }
        }

        private static void ObservePhase4(GameManager g, int minute, Phase4Ledger l)
        {
            FrontOperationsState ops = g.Context.Services.Get<FrontOperationsState>();
            if (!ops.Active) return;
            if (l.ActiveAt < 0)
            {
                l.ActiveAt = minute;
                l.ActiveNow = ops.Now;
            }

            PerimeterState perimeter = g.Context.Services.Get<PerimeterState>();
            SectorIntegrityState integrity = g.Context.Services.Get<SectorIntegrityState>();
            FrontAlertState alerts = g.Context.Services.Get<FrontAlertState>();
            l.MaxIndex = Math.Max(l.MaxIndex, ops.Index);
            foreach (FrontSector s in perimeter.Sectors)
            {
                if (s.Fallen && !l.FallAt.ContainsKey(s.Callsign))
                {
                    l.FallAt[s.Callsign] = minute;
                    l.FallNow[s.Callsign] = ops.Now;
                }


                // Coherencia de la alerta de estado: el grado de la alerta no queda por debajo del estado del sector más de 2 min.
                if (!alerts.Active) continue;
                SectorIntegrity si = integrity.Of(s);
                int status = s.Fallen ? (int)Data.Definitions.SectorStatus.Fallen : si != null ? (int)si.Status : (int)s.Status;
                AlertRuleDefinition rule = alerts.RuleFor(AlertKind.Integrity, status);
                FrontAlert a = alerts.Of(s, AlertKind.Integrity);
                bool ok = rule == null || (a != null && a.Rule.Threshold >= rule.Threshold);
                int streak;
                l.Mismatch.TryGetValue(s.Callsign, out streak);
                streak = ok ? 0 : streak + 1;
                l.Mismatch[s.Callsign] = streak;
                if (streak == 3)
                {
                    l.Incoherent++;
                    if (l.Faults.Count < 8) l.Faults.Add("ALERTA " + s.Callsign + " MIN " + minute);
                }
            }

            if (alerts.Active) l.AlertChecks++;

            // Cada parte diario cuadra con la relación de bajas, el reloj de estados y las caídas.
            OperationsReport r = ops.Reports.Count > 0 ? ops.Reports[0] : null;
            if (r != null && !r.Immediate && r.Minute != l.LastReport)
            {
                // Marco de la campaña (minuto de ThreatState): el libro abre con la Jefatura y cada parte diario lo cierra.
                long from = l.LastReport >= 0 ? l.LastReport : l.ActiveNow - 1;
                GarrisonState garrison = g.Context.Services.Get<GarrisonState>();
                long fromS = from * 60, toS = r.Minute * 60;
                int killed = garrison.Register.Count(c => c.Kind == CasualtyKind.Killed && c.Time > fromS && c.Time <= toS);
                int wounded = garrison.Register.Count(c => c.Kind != CasualtyKind.Killed && c.Time > fromS && c.Time <= toS);
                int falls = l.FallNow.Values.Count(m => m > from && m <= r.Minute);
                bool clock = r.Rows.All(w => Math.Abs(w.Minutes.Sum() - (r.Minute - from)) <= 1);
                bool sums = r.Rows.Sum(w => w.Killed) == r.Killed && r.Rows.Sum(w => w.Fired) == r.Fired && r.Rows.Sum(w => w.Contacts) == r.Contacts;
                l.Reports++;
                if (killed == r.Killed && wounded == r.Wounded && falls == r.Falls && clock && sums) l.ReportChecks++;
                else if (l.Faults.Count < 8)
                    l.Faults.Add("PARTE D+" + r.Day + ": BAJAS " + r.Killed + "/" + killed + " HERIDOS " + r.Wounded + "/" + wounded + " CAÍDAS " + r.Falls + "/" + falls + (clock ? string.Empty : " RELOJ " + string.Join(",", r.Rows.Select(w => w.Minutes.Sum())) + " DE " + (r.Minute - from)) + (sums ? string.Empty : " SUMAS"));
                l.LastReport = r.Minute;
                if (l.FirstReport.Length == 0) l.FirstReport = r.Text;
            }

            if (minute % 120 == 0)
            {
                ulong before = g.ComputeStateHash();
                l.Front.Refresh(g);
                l.Refreshes++;
                if (g.ComputeStateHash() != before) l.ReadOnlyBreaks++;
                FrontOperationsPanel p = l.Front.Operations;
                if (!l.Staffed && p.Proposals.Count > 0 && l.Panel.Length == 0 && ops.Assessment >= FrontAssessment.Tense)
                    l.Panel = p.AssessmentText + " · " + p.Sectors[0].Callsign + " " + p.Sectors[0].Breakdown + " · " + p.ProposalText + " · " + p.Proposals[0].Title + ": " + p.Proposals[0].Text;
                if (!l.Staffed && l.Sitrep.Length == 0 && ops.Assessment >= FrontAssessment.Tense) l.Sitrep = ops.SitrepClause();
            }
        }
    }
}
