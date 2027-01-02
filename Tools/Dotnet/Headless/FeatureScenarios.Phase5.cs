using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Combat.Fatigue;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Presentation;
using Retaguardia.Progression.Contracts;
using Retaguardia.Progression.Doctrine;
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Research;
using Retaguardia.Progression.Staff;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>Jornada desde la que cesa la actividad simulada de industria y convoyes: el frente se estabiliza.</summary>
        private const int P5StallDay = 6;

        private const int P5MaxDays = 18;

        private const int P5Days2 = 3;

        private const int P5TwinSave = 3 * 1440 + 370;

        /// <summary>Lo que se mide de cada línea de la campaña integral de Fase 5.</summary>
        private sealed class Phase5Ledger
        {
            public readonly HqStaffModel Tab = new HqStaffModel();
            public bool Delegates;
            public int ExpectedReviews, ExpectedReports, Refreshes, ReadOnlyBreaks, PanelFaults, AdviceFaults, PertinenceFaults;
            public long RequestedAt = -1;
            public double GainAtRequest = -1, AverageAtRequest;
            public readonly List<(int Day, double Valuation, double Gain, int Actions, int Open)> Series = new List<(int, double, double, int, int)>();
        }

        /// <summary>
        /// 0.0.70: cierre de la Fase 5, campaña integral. Tres partidas con la misma semilla y la conducción del escenario de
        /// investigación (material cada jornada, actividad de industria y convoyes hasta la jornada 6, después el frente se
        /// estabiliza). JEFATURA delega en la Jefatura de Estado Mayor las cuatro competencias en el minuto 2; MANDO PASIVO
        /// no delega ni resuelve nada; la gemela de JEFATURA se guarda y se carga el día 3. La campaña 1 dura hasta que la
        /// Jefatura solicita el repliegue por la asesoría; el mando lo confirma y JEFATURA sigue 3 jornadas en la campaña 2
        /// con lo heredado. Comprueba la revisión horaria y el parte diario, cada competencia por delegación (estudios,
        /// recomendación del cuadro doctrinal, contratos con el ritmo medido y entregas, repliegue aconsejado), las propuestas
        /// del mando pasivo, la ventaja de valoración, la gemela, el legado de las delegaciones y de las Fases 5 en el
        /// repliegue, el panel de MANDO y el coste.
        /// </summary>
        private static void Phase5Campaign(Report report, ulong seed)
        {
            GameManager a = Program.CreateGame(seed);
            a.Start();
            GameManager p = Program.CreateGame(seed);
            p.Start();
            GameManager w = Program.CreateGame(seed);
            w.Start();
            int tps = a.Config.TicksPerSecond;
            var la = new Phase5Ledger { Delegates = true };
            var lp = new Phase5Ledger();
            var lw = new Phase5Ledger { Delegates = true };
            bool twinLoaded = false;
            string twinState = string.Empty;
            HqStaffState sa = a.Context.Services.Get<HqStaffState>();
            PrestigeState pa = a.Context.Services.Get<PrestigeState>();
            int minute = 0;
            while (minute < P5MaxDays * 1440 && !pa.Requested)
            {
                minute++;
                Phase5Minute(a, minute, la, tps, true);
                Phase5Minute(p, minute, lp, tps, false);
                if (w != null) Phase5Minute(w, minute, lw, tps, false);
                if (minute != P5TwinSave || w == null) continue;
                var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                saves.Save(w, SaveReason.Manual);
                LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), w.Config);
                HqStaffState lt = load.Game != null ? load.Game.Context.Services.Get<HqStaffState>() : null;
                twinLoaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0 && lt != null && lt.Started && lt.DelegatedCount == sa.DelegatedCount
                             && lt.TotalActions == sa.TotalActions && lt.Series.Count == sa.Series.Count && lt.SnapshotAt == sa.SnapshotAt
                             && load.Game.ComputeStateHash() == w.ComputeStateHash() && w.ComputeStateHash() == a.ComputeStateHash();
                twinState = lt != null
                    ? "DELEGADAS " + lt.DelegatedText() + " · " + lt.TotalActions + " ACTUACIONES · " + lt.Reports.Count + " PARTES · FOTO " + RearPersonnelWhen(lt.SnapshotAt)
                    : "CARGA " + load.Status;
                w.Dispose();
                w = load.Game;
            }

            bool requested = pa.Requested;
            bool twinEnd = w != null && w.ComputeStateHash() == a.ComputeStateHash();
            HqStaffState sp = p.Context.Services.Get<HqStaffState>();
            PrestigeState pp = p.Context.Services.Get<PrestigeState>();
            ResearchState ra = a.Context.Services.Get<ResearchState>(), rp = p.Context.Services.Get<ResearchState>();
            DoctrineBoardState ba = a.Context.Services.Get<DoctrineBoardState>(), bp = p.Context.Services.Get<DoctrineBoardState>();
            DoctrineState da = a.Context.Services.Get<DoctrineState>();
            ContractState ca = a.Context.Services.Get<ContractState>(), cp = p.Context.Services.Get<ContractState>();
            int days1 = minute / 1440;
            int actions1 = sa.TotalActions, codified1 = da.CodifiedCount(), credit1 = ca.Credit, earned1 = pa.Earned;
            double valuation1 = pa.Valuation;
            int studyActions = sa.ActionsOf(StaffArea.Research), doctrineActions = sa.ActionsOf(StaffArea.Doctrine), contractActions = sa.ActionsOf(StaffArea.Contracts);
            int regroupActions = sa.ActionsOf(StaffArea.Regroup);
            int passiveOpen = sp.OpenCount;
            bool passivePertinent = sp.Proposals.Where(x => x.IsOpen).All(sp.Pertinent);

            Line("CAMPAÑA 1: " + days1 + " JORNADAS Y " + (minute % 1440) / 60 + " H · SOLICITUD DE REPLIEGUE " + (requested ? "POR DELEGACIÓN EL " + RearPersonnelWhen(la.RequestedAt) : "NO CURSADA")
                 + " · ACTIVIDAD SIMULADA HASTA LA JORNADA " + P5StallDay + " COMO MÁXIMO");
            Line("JEFATURA: DELEGADAS " + sa.DelegatedText() + " · " + sa.Reviews + " REVISIONES · " + sa.Reports.Count + " PARTES · " + sa.TotalActions + " ACTUACIONES (EST " + studyActions
                 + " · DOC " + doctrineActions + " · CTR " + contractActions + " · REP " + regroupActions + ") · " + sa.TotalRefusals + " ÓRDENES SIN EFECTO · " + sa.TotalRaised + " PROPUESTAS");
            Line("MANDO PASIVO: DELEGADAS " + sp.DelegatedText() + " · " + sp.Reviews + " REVISIONES · " + sp.TotalRaised + " PROPUESTAS (" + passiveOpen + " ABIERTAS, " + sp.TotalLapsed + " DECAÍDAS, "
                 + sp.TotalApproved + " APROBADAS, " + sp.TotalDeclined + " DENEGADAS)");
            Line(string.Format(CultureInfo.InvariantCulture, "{0,-5} {1,8} {2,8} {3,6} {4,8}", "PARTE", "VALOR.", "+24 H", "ACT.", "PASIVO"));
            for (int i = 0; i < la.Series.Count; i++)
            {
                var x = la.Series[i];
                double y = i < lp.Series.Count ? lp.Series[i].Valuation : 0;
                Line(string.Format(CultureInfo.InvariantCulture, "D+{0,-3} {1,8:0.00} {2,8:0.00} {3,6} {4,8:0.00}", x.Day, x.Valuation, x.Gain, x.Actions, y));
            }

            Line("ESTUDIOS: CERRADOS " + ra.TotalClosed + " (JEFATURA) / " + rp.TotalClosed + " (PASIVO) · ABIERTOS " + ra.TotalOpened + " / " + rp.TotalOpened);
            Line("DOCTRINA: ÍNDICE DEL CUADRO " + ba.Index.ToString("0.0", CultureInfo.InvariantCulture) + " / " + bp.Index.ToString("0.0", CultureInfo.InvariantCulture) + " · RECOMENDACIONES ATENDIDAS "
                 + ba.Adopted + " / " + bp.Adopted + " · CODIFICADOS " + codified1);
            Line("CONTRATOS: CRÉDITO " + ca.Credit + " / " + cp.Credit + " · ACEPTADOS " + ca.TotalAccepted + " / " + cp.TotalAccepted + " · CUMPLIDOS " + ca.TotalFulfilled + " · INCUMPLIDOS "
                 + (ca.TotalFailed + ca.TotalAbandoned));
            Line("ALTO MANDO: VALORACIÓN " + pa.Valuation.ToString("0.00", CultureInfo.InvariantCulture) + " / " + pp.Valuation.ToString("0.00", CultureInfo.InvariantCulture) + " · EXPEDIENTES "
                 + pa.Earned + " / " + pp.Earned + " · ASESORÍA AL SOLICITAR: +" + la.GainAtRequest.ToString("0.00", CultureInfo.InvariantCulture) + " EN 24 H, MEDIA "
                 + la.AverageAtRequest.ToString("0.00", CultureInfo.InvariantCulture));
            Line("GEMELA (D+3 12:10): " + twinState + " · " + (twinLoaded ? "CARGADA IDÉNTICA" : "DISTINTA") + " · AL CIERRE DE LA CAMPAÑA " + (twinEnd ? "IDÉNTICA" : "DISTINTA"));

            report.Check("JEFATURA: en servicio en el primer minuto, una revisión por hora y un parte por jornada en las dos líneas",
                sa.Started && sp.Started && sa.Reviews == la.ExpectedReviews && sp.Reviews == lp.ExpectedReviews && la.ExpectedReviews > 24 * 5
                && la.Series.Count == la.ExpectedReports && lp.Series.Count == lp.ExpectedReports && sa.Series.Count == Math.Min(sa.Office.SeriesDays, la.ExpectedReports));
            report.Check("ESTUDIOS POR DELEGACIÓN: cada expediente abierto lo abrió la Jefatura y se cierran expedientes que el mando pasivo no abre",
                studyActions == ra.TotalOpened && ra.TotalClosed >= 2 && rp.TotalOpened == 0 && rp.TotalClosed == 0);
            report.Check("DOCTRINA POR DELEGACIÓN: la Jefatura atiende el cuadro de mando y el índice doctrinal supera al del mando pasivo",
                doctrineActions >= 1 && doctrineActions == ba.Adopted && bp.Adopted == 0 && ba.Index > bp.Index);
            report.Check("CONTRATOS POR DELEGACIÓN: aceptados con el ritmo medido, más cumplidos que incumplidos y crédito por encima del inicial",
                ca.TotalAccepted >= 3 && contractActions >= ca.TotalAccepted && ca.TotalFulfilled > ca.TotalFailed + ca.TotalAbandoned && ca.Credit > ca.Office.StartCredit
                && cp.TotalAccepted == 0 && cp.Credit == cp.Office.StartCredit);
            report.Check("ASESORÍA DE REPLIEGUE: solicitado una vez por delegación, autorizado y con lo ganado en 24 h por debajo del 60 % de la media diaria",
                requested && regroupActions == 1 && la.AdviceFaults == 0 && la.GainAtRequest >= 0 && la.GainAtRequest < sa.Office.RegroupRatio * la.AverageAtRequest);
            report.Check("MANDO PASIVO: propuestas por competencia, una abierta como mucho por área y solo mientras proceden; sin delegar nada no actúa",
                sp.TotalRaised > 0 && passiveOpen <= HqStaffState.AreaCount && sp.TotalRaised == passiveOpen + sp.TotalLapsed && sp.TotalActions == 0 && passivePertinent
                && lp.PertinenceFaults == 0 && sa.TotalRaised == 0);
            report.Check("VENTAJA: con la Jefatura, mejor valoración del Alto Mando y más expedientes que con el mando pasivo",
                pa.Valuation > pp.Valuation && pa.Earned > pp.Earned);
            report.Check("FASE 5: gemela guardada el día 3 e idéntica hasta el cierre de la campaña", twinLoaded && twinEnd);

            // Repliegue: el mando confirma la solicitud de la Jefatura.
            RegroupOutcome outcome = RegroupService.Execute(a, cfg => Program.CreateGameUnstarted(cfg));
            bool executed = outcome.Executed;
            GameManager a2 = outcome.Game;
            a.Dispose();
            p.Dispose();
            w?.Dispose();
            if (!executed || a2 == null)
            {
                Line("REPLIEGUE NO EJECUTADO: " + outcome.Detail);
                report.Check("REPLIEGUE: ejecutado con lo heredado", false);
                a2?.Dispose();
                return;
            }

            var l2 = new Phase5Ledger { Delegates = false };
            for (int m2 = 1; m2 <= P5Days2 * 1440; m2++) Phase5Minute(a2, m2, l2, tps, true);
            HqStaffState s2 = a2.Context.Services.Get<HqStaffState>();
            PrestigeState p2 = a2.Context.Services.Get<PrestigeState>();
            DoctrineState d2 = a2.Context.Services.Get<DoctrineState>();
            ContractState c2 = a2.Context.Services.Get<ContractState>();
            ResearchState r2 = a2.Context.Services.Get<ResearchState>();
            string entry = a2.Log.FindLatestContaining("JEFATURA DE ESTADO MAYOR EN SERVICIO").Message ?? string.Empty;
            Line("CAMPAÑA 2: " + P5Days2 + " JORNADAS · DELEGADAS " + s2.DelegatedText() + (s2.Inherited ? " (HEREDADAS)" : string.Empty) + " · " + s2.PastActions + " ACTUACIONES ANTERIORES · "
                 + s2.TotalActions + " EN LA CAMPAÑA (EST " + s2.ActionsOf(StaffArea.Research) + " · CTR " + s2.ActionsOf(StaffArea.Contracts) + ")");
            Line("  LEGADO: CAMPAÑA " + p2.Campaign + " · EXPEDIENTES GANADOS " + p2.TotalEarned + " (EN BASE CENTRAL " + p2.Held.ToString("0", CultureInfo.InvariantCulture) + ")" + " · CODIFICADOS " + d2.CodifiedCount() + " (EN LA 1: " + codified1
                 + ") · CRÉDITO " + c2.Credit + " (AL REPLEGAR " + credit1 + ") · ESTUDIOS CERRADOS " + r2.TotalClosed);
            report.Check("REPLIEGUE Y LEGADO: las cuatro delegaciones, las actuaciones, la doctrina codificada, el crédito y el archivo pasan a la campaña 2",
                p2.Campaign == 2 && s2.Inherited && s2.DelegatedCount == HqStaffState.AreaCount && s2.PastActions == actions1 && s2.PastCampaigns == 1 && d2.CodifiedCount() >= codified1
                && c2.PastFulfilled == ca.TotalFulfilled && p2.TotalEarned == earned1 && entry.Contains("HEREDADAS DE 1 CAMPAÑA"));
            report.Check("CAMPAÑA 2: la Jefatura sigue actuando desde la primera revisión con lo heredado",
                s2.ActionsOf(StaffArea.Research) >= 1 && s2.Reviews == l2.ExpectedReviews && s2.TotalRaised == 0 && r2.TotalOpened == s2.ActionsOf(StaffArea.Research));

            HqStaffModel model = l2.Tab;
            ulong hash = a2.ComputeStateHash();
            model.Refresh(a2);
            bool readOnly = a2.ComputeStateHash() == hash;
            report.Check("PANEL MANDO: competencias, propuestas, parte y asesoría sin alterar la partida",
                l2.Refreshes > 0 && l2.ReadOnlyBreaks + la.ReadOnlyBreaks == 0 && l2.PanelFaults + la.PanelFaults == 0 && readOnly && model.Visible && model.Delegations.Count == HqStaffState.AreaCount
                && model.Delegations.All(x => x.Delegated) && model.Proposals.Count == 0 && model.ReportLines.Count == s2.Reports[0].Lines.Count);

            // Coste: seis horas más de la campaña 2 con todo delegado.
            long measured = 6L * 60 * tps;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            a2.Step(measured);
            watch.Stop();
            double us = watch.Elapsed.TotalMilliseconds * 1000.0 / measured, perCycle = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            var fresh = new HqStaffModel();
            var refresh = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++)
            {
                fresh.Refresh(a2);
                a2.Context.Services.Get<HqStaffState>().Touch();
            }

            refresh.Stop();
            double ms = refresh.Elapsed.TotalMilliseconds / 20;
            Line("COSTE CON LA JEFATURA DE ESTADO MAYOR: " + us.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + perCycle.ToString("0.0", CultureInfo.InvariantCulture)
                 + " B/CICLO · REFRESCO DEL PANEL " + ms.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
            report.Check("FASE 5: coste estable (< 50 µs y < 128 B por ciclo; refresco del panel < 10 ms)", us < 50 && perCycle < 128 && ms < 10);
            PanelRefreshCheck(report, a2, "CAMPAÑA 2", true);
            a2.Dispose();
        }

        /// <summary>
        /// Un minuto de la campaña integral: entorno del escenario de investigación (autorizaciones, rotación, puestos
        /// abastecidos, material cada jornada y actividad hasta la jornada de estabilización) y comprobaciones de la Jefatura.
        /// </summary>
        private static void Phase5Minute(GameManager g, int minute, Phase5Ledger l, int tps, bool tabs)
        {
            HqStaffState s = g.Context.Services.Get<HqStaffState>();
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
                if (l.Delegates)
                {
                    foreach (StaffArea area in new[] { StaffArea.Research, StaffArea.Doctrine, StaffArea.Contracts, StaffArea.Regroup })
                        g.Enqueue(new SetHqDelegationCommand(area, true));
                }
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

                if ((s.Now + 1) / 1440 < P5StallDay)
                {
                    foreach (var act in RchActivity) g.Context.Counters.Add(act.Counter, act.PerDay);
                }
            }

            PrestigeState prestige = g.Context.Services.Get<PrestigeState>();
            bool requestedBefore = prestige.Requested;
            double gain = s.LastGain, average = s.LastAverage;
            bool advised = s.RegroupAdvised();
            g.Step(tps);
            long now = s.Now;
            if (s.Started && now % 60 == s.Office.ReviewMinute) l.ExpectedReviews++;
            if (s.Started && now % 1440 == s.Office.ReportMinute)
            {
                l.ExpectedReports++;
                HqReport r = s.Reports.Count > 0 ? s.Reports[0] : null;
                if (r != null && r.Minute == now) l.Series.Add((r.Day, r.Valuation, r.Gain, r.Actions, r.Open));
            }

            if (!requestedBefore && prestige.Requested)
            {
                l.RequestedAt = now;
                l.GainAtRequest = gain;
                l.AverageAtRequest = average;
                // La Jefatura solo solicita con la asesoría a favor, en una revisión y con el repliegue autorizado.
                if (!advised || now % 60 != s.Office.ReviewMinute || !s.IsDelegated(StaffArea.Regroup)) l.AdviceFaults++;
            }

            if (!l.Delegates && s.Started && now % 60 == s.Office.ReviewMinute)
            {
                foreach (HqProposal x in s.Proposals)
                {
                    if (x.IsOpen && !s.Pertinent(x)) l.PertinenceFaults++;
                }
            }

            if (!tabs || now % 360 != 30) return;
            ulong hash = g.ComputeStateHash();
            l.Tab.Refresh(g);
            l.Refreshes++;
            if (g.ComputeStateHash() != hash) l.ReadOnlyBreaks++;
            if (l.Tab.Visible && (l.Tab.Delegations.Count != HqStaffState.AreaCount || l.Tab.Proposals.Count != s.OpenCount)) l.PanelFaults++;
        }
    }
}
