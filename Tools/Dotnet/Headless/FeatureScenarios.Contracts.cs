using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Presentation;
using Retaguardia.Progression.Contracts;
using Retaguardia.Progression.Prestige;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int CtrDays = 10;
        private const int CtrTwinSave = 5 * 1440 + 30;

        /// <summary>Lo que se mide de una campaña del escenario de contratos.</summary>
        private sealed class ContractLedger
        {
            public readonly ResearchLedger Drive = new ResearchLedger(true);
            public readonly ContractModel Tab = new ContractModel();
            public bool Accepts;
            public long StartedAt = -1, EntrySequence;
            public int EntryFaults;
            public int Pliegos, PliegoFaults, EligibleFaults, Accepted, Declined, AcceptFaults, Deliveries, DeliverFaults;
            public int Closures, ClosureFaults, CreditFaults, RewardFaults, MeasureChecks, MeasureFaults, Refreshes, ReadOnlyBreaks, PanelFaults;
            public int Seen, LastCredit = -1, LastPliegoDay = -1;
            public readonly Dictionary<int, ContractRun> Runs = new Dictionary<int, ContractRun>();
            public readonly Dictionary<string, double> Snapshot = new Dictionary<string, double>(StringComparer.Ordinal);
            public readonly List<AcceptContractCommand> Pending = new List<AcceptContractCommand>();
            public readonly List<DeliverContractCommand> Deliver = new List<DeliverContractCommand>();
            public readonly List<string> Actions = new List<string>();
            public readonly List<(int Day, int Credit, int Fulfilled, int Failed, double Dossiers)> Days = new List<(int, int, int, int, double)>();
        }

        /// <summary>
        /// 0.0.69: contratos del Alto Mando. Una campaña de 10 días con la conducción del escenario de investigación. La línea
        /// CONTRATOS, en cada pliego, acepta en orden lo que su plana mayor estima cumplible con el ritmo de las últimas 24 h
        /// (cifra con un 5 % de margen, límite sin subida del contador, entrega con lo que hay en Base Central) y entrega cada
        /// hora; la línea CONTROL, con la misma semilla, no acepta nada. Comprueba la entrada en servicio, un pliego al alba de
        /// cada jornada con sus ofertas elegibles y completas, cada cierre contra su regla (cifra y entrega al alcanzarse o
        /// al vencer, límite al rebasarse o al vencer), la cuenta del crédito cierre a cierre, la recompensa en Base Central,
        /// las medidas en el registro, los contadores y méritos del prestigio, la ventaja, una gemela guardada el día 5, el
        /// panel de ARCHIVO y el coste.
        /// </summary>
        private static void Contracts(Report report, ulong seed)
        {
            GameManager a = Program.CreateGame(seed);
            a.Start();
            GameManager c = Program.CreateGame(seed);
            c.Start();
            GameManager w = Program.CreateGame(seed);
            w.Start();
            int tps = a.Config.TicksPerSecond;
            var la = new ContractLedger { Accepts = true };
            var lc = new ContractLedger();
            var lw = new ContractLedger { Accepts = true };
            bool twinLoaded = false;
            string twinState = string.Empty;
            for (int minute = 1; minute <= CtrDays * 1440; minute++)
            {
                ContractMinute(a, minute, la, tps, true);
                ContractMinute(c, minute, lc, tps, false);
                if (w != null) ContractMinute(w, minute, lw, tps, false);
                if (minute != CtrTwinSave || w == null) continue;
                var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                saves.Save(w, SaveReason.Manual);
                LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), w.Config);
                ContractState lt = load.Game != null ? load.Game.Context.Services.Get<ContractState>() : null;
                ContractState at = a.Context.Services.Get<ContractState>();
                twinLoaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0 && lt != null && lt.Started && lt.Credit == at.Credit
                             && lt.Active.Count == at.Active.Count && lt.Offers.Count == at.Offers.Count && lt.Measures.Count == at.Measures.Count
                             && load.Game.ComputeStateHash() == w.ComputeStateHash() && w.ComputeStateHash() == a.ComputeStateHash();
                twinState = lt != null
                    ? "CRÉDITO " + lt.Credit + " · " + lt.Active.Count + " EN CURSO · " + lt.Offers.Count + " OFERTAS · " + lt.Measures.Count + " MEDIDAS · " + lt.Book.Count + " EN EL LIBRO"
                    : "CARGA " + load.Status;
                w.Dispose();
                w = load.Game;
                // Los contratos en curso de la gemela son otros objetos tras cargar: se vuelven a seguir.
                lw.Runs.Clear();
                foreach (ContractRun r in lt.Active) lw.Runs[r.Serial] = r;
            }

            bool twinEnd = w != null && w.ComputeStateHash() == a.ComputeStateHash();
            ContractState sa = a.Context.Services.Get<ContractState>(), sc = c.Context.Services.Get<ContractState>();
            PrestigeState pa = a.Context.Services.Get<PrestigeState>(), pc = c.Context.Services.Get<PrestigeState>();
            EconomyState ea = a.Context.Services.Get<EconomyState>(), ec = c.Context.Services.Get<EconomyState>();
            ItemId dossiers = ea.Catalog.Require("res.dossiers");
            double da = ea.Base.Get(dossiers), dc = ec.Base.Get(dossiers);

            Line("ENTRADA EN SERVICIO: " + RearPersonnelWhen(la.StartedAt) + " · " + sa.Catalog.ContractList.Count + " CONTRATOS EN CATÁLOGO · " + sa.Slots + " PLAZAS · "
                 + sa.Office.Offers + " OFERTAS DE BASE, +1 CON CRÉDITO " + string.Join(" Y ", sa.Office.CreditSteps));
            Line("PLIEGOS: " + la.Pliegos + " (CONTRATOS) · " + lc.Pliegos + " (CONTROL) · OFRECIDOS " + sa.TotalOffered + " / " + sc.TotalOffered + " · FALLOS " + (la.PliegoFaults + lc.PliegoFaults)
                 + " DE PLIEGO, " + (la.EligibleFaults + lc.EligibleFaults) + " DE ELEGIBILIDAD");
            Line("CONTRATOS: " + la.Accepted + " ACEPTADOS · " + la.Declined + " SIN ACEPTAR POR ESTIMACIÓN · " + la.Deliveries + " ENTREGAS · " + sa.TotalFulfilled + " CUMPLIDOS · "
                 + sa.TotalFailed + " INCUMPLIDOS · " + sa.TotalExpired + " RETIRADOS");
            Line("  " + string.Join(" → ", la.Actions));
            Line("CIERRES COMPROBADOS: " + la.Closures + " · FALLOS " + la.ClosureFaults + " DE REGLA, " + la.CreditFaults + " DE CRÉDITO, " + la.RewardFaults + " DE RECOMPENSA · MEDIDAS "
                 + la.MeasureChecks + " COMPROBACIONES (" + la.MeasureFaults + " FALLOS)");
            for (int i = Math.Min(sa.Book.Count, 4) - 1; i >= 0; i--)
            {
                ContractClosure b = sa.Book[i];
                Line("  LIBRO: " + RearPersonnelWhen(b.Minute) + " · " + b.Serial + " " + b.Abbr + " " + (b.End == ContractEnd.Fulfilled ? "CUMPLIDO" : b.End == ContractEnd.Failed ? "INCUMPLIDO" : "RESCINDIDO") + " · " + b.CreditBefore + " → " + b.CreditAfter
                     + (b.Received.Length > 0 ? " · " + b.Received : string.Empty));
            }

            Line(string.Format(CultureInfo.InvariantCulture, "{0,-4} {1,24} {2,10}", "DÍA", "CONTRATOS CRÉD/CUM/INC/EXPED", "CONTROL CRÉD/EXPED"));
            for (int i = 0; i < la.Days.Count; i++)
            {
                var x = la.Days[i];
                var y = i < lc.Days.Count ? lc.Days[i] : (x.Day, 0, 0, 0, 0.0);
                Line(string.Format(CultureInfo.InvariantCulture, "D+{0,-2} {1,8} / {2,2} / {3,2} / {4,4:0} {5,6} / {6,4:0}", x.Day, x.Credit, x.Fulfilled, x.Failed, x.Dossiers, y.Item2, y.Item5));
            }

            MeritScore ma = pa.Scores.First(m => m.Id == "prs.merit.contracts"), mb = pa.Scores.First(m => m.Id == "prs.merit.breaches");
            Line("CIERRE CONTRATOS: CRÉDITO " + sa.Credit + "/100 · " + sa.OfferCount + " OFERTAS POR PLIEGO · RECOMPENSA ×" + sa.RewardFactor.ToString("0.00", CultureInfo.InvariantCulture)
                 + " · EXPEDIENTES " + da.ToString("0", CultureInfo.InvariantCulture) + " · MÉRITOS " + ma.Score.ToString("+0;−0;0", CultureInfo.InvariantCulture) + " / "
                 + mb.Score.ToString("+0;−0;0", CultureInfo.InvariantCulture) + " · VALORACIÓN " + pa.Valuation.ToString("0.00", CultureInfo.InvariantCulture));
            Line("CIERRE CONTROL: CRÉDITO " + sc.Credit + "/100 · EXPEDIENTES " + dc.ToString("0", CultureInfo.InvariantCulture) + " · VALORACIÓN " + pc.Valuation.ToString("0.00", CultureInfo.InvariantCulture));
            Line("GEMELA (D+5 06:30): " + twinState + " · " + (twinLoaded ? "CARGADA IDÉNTICA" : "DISTINTA") + " · AL CIERRE " + (twinEnd ? "IDÉNTICA" : "DISTINTA"));

            report.Check("ENLACE: entra en servicio en el primer minuto con un solo parte y remite un pliego al alba de cada jornada desde D+1",
                la.StartedAt >= 0 && la.EntryFaults + lc.EntryFaults == 0 && la.Pliegos == CtrDays && lc.Pliegos == CtrDays && la.PliegoFaults + lc.PliegoFaults == 0);
            report.Check("PLIEGO: ofertas sin repetir, en orden del catálogo, con la cantidad de su jornada, todas elegibles y tantas como el crédito y la reserva permiten",
                la.EligibleFaults + lc.EligibleFaults == 0 && sc.TotalOffered == CtrDays * sc.Office.Offers && sa.TotalOffered >= CtrDays * sa.Office.Offers - 2);
            report.Check("CIERRES: cifra y entrega al alcanzarse o al vencer, límite al rebasarse o al vencer; crédito cierre a cierre y recompensa en Base Central",
                la.Closures >= 6 && la.Closures == sa.TotalFulfilled + sa.TotalFailed + sa.TotalAbandoned && la.ClosureFaults == 0 && la.CreditFaults == 0 && la.RewardFaults == 0
                && sa.TotalFulfilled >= 4);
            report.Check("MEDIDAS: cada medida de contrato en el registro mientras rige, retirada al vencer; los contratos rehusados o vencidos no dejan ninguna",
                la.MeasureChecks >= CtrDays * 20 && la.MeasureFaults + lc.MeasureFaults == 0 && sc.Measures.Count == 0);
            report.Check("CONTADORES Y MÉRITOS: aceptados, cumplidos e incumplidos en los contadores de la campaña y en los méritos del repliegue",
                a.Context.Counters.Get(ContractState.AcceptedCounter) == sa.TotalAccepted && a.Context.Counters.Get(ContractState.FulfilledCounter) == sa.TotalFulfilled
                && a.Context.Counters.Get(ContractState.FailedCounter) == sa.TotalFailed + sa.TotalAbandoned
                && Math.Abs(ma.Score - Math.Min(6, sa.TotalFulfilled)) < 1e-9 && Math.Abs(mb.Score + Math.Min(4, sa.TotalFailed + sa.TotalAbandoned)) < 1e-9);
            report.Check("VENTAJA: con contratos, más crédito, más expedientes de doctrina y mejor valoración que CONTROL, que conserva su crédito inicial",
                sa.Credit > sc.Credit && sc.Credit == sc.Office.StartCredit && da > dc && pa.Valuation > pc.Valuation && sc.TotalExpired + sc.Offers.Count == sc.TotalOffered && sc.TotalAccepted == 0);
            report.Check("CONTRATOS: gemela guardada el día 5 e idéntica hasta el final", twinLoaded && twinEnd);
            ContractModel m = la.Tab;
            m.Refresh(a);
            report.Check("PANEL ARCHIVO: crédito, pliego, contratos en curso, medidas, libro y diario sin alterar la partida",
                la.Refreshes > 0 && la.ReadOnlyBreaks == 0 && la.PanelFaults == 0 && m.Visible && m.Offers.Count == sa.Offers.Count && m.Runs.Count == sa.Active.Count
                && m.Book.Count == sa.Book.Count && m.Journal.Count == sa.Journal.Count);

            // Coste: seis horas más de CONTRATOS con el enlace en servicio.
            long measured = 6L * 60 * tps;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            a.Step(measured);
            watch.Stop();
            double us = watch.Elapsed.TotalMilliseconds * 1000.0 / measured, perCycle = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            var model = new ContractModel();
            var refresh = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) model.Refresh(a);
            refresh.Stop();
            double ms = refresh.Elapsed.TotalMilliseconds / 20;
            Line("COSTE CON EL ENLACE DEL ALTO MANDO: " + us.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + perCycle.ToString("0.0", CultureInfo.InvariantCulture)
                 + " B/CICLO · REFRESCO DEL PANEL " + ms.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
            report.Check("CONTRATOS: coste estable (< 50 µs y < 128 B por ciclo; refresco del panel < 10 ms)", us < 50 && perCycle < 128 && ms < 10);
            a.Dispose();
            c.Dispose();
            w?.Dispose();
        }

        private static void ContractMinute(GameManager g, int minute, ContractLedger l, int tps, bool tabs)
        {
            ContractState s = g.Context.Services.Get<ContractState>();
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            ItemId dossiers = eco.Catalog.Require("res.dossiers");
            if (minute == 1) TakeSnapshot(g, s, l);
            if (l.Accepts && s.Started && s.LastPliegoDay >= 0 && s.LastPliegoDay != l.LastPliegoDay && s.Now == s.LastPliegoDay * 1440L + s.Office.PliegoMinute) ContractPolicy(g, s, l);
            if (l.Accepts && s.Started && s.Now % 60 == 30)
            {
                foreach (ContractRun r in s.Active)
                {
                    if (r.Definition.Goal != ContractGoal.Deliver || r.AcceptedAt == s.Now) continue;
                    if (s.CanDeliver(r.Id, out string _) != ContractResult.Ok) continue;
                    var d = new DeliverContractCommand(r.Id);
                    l.Deliver.Add(d);
                    g.Enqueue(d);
                }
            }

            double held = eco.Base.Get(dossiers);
            ResearchMinute(g, minute, l.Drive, tps, false);
            long now = s.Now;
            if (l.StartedAt < 0 && s.Started)
            {
                l.StartedAt = now;
                Core.Logging.LogEntry entry = g.Log.FindLatestContaining("ENLACE DEL ALTO MANDO EN SERVICIO");
                if (entry.IsValid) l.EntrySequence = entry.Sequence;
                else l.EntryFaults++;
                l.LastCredit = s.Credit;
            }
            else if (s.Started && now % 360 == 15)
            {
                Core.Logging.LogEntry entry = g.Log.FindLatestContaining("ENLACE DEL ALTO MANDO EN SERVICIO");
                // Un solo parte de entrada en la campaña: si sigue en el diario, es siempre el mismo.
                if (entry.IsValid && entry.Sequence != l.EntrySequence) l.EntryFaults++;
            }

            for (int i = 0; i < l.Pending.Count; i++)
            {
                AcceptContractCommand p = l.Pending[i];
                if (p.Result != ContractResult.Ok) l.AcceptFaults++;
                else l.Accepted++;
            }

            l.Pending.Clear();
            for (int i = 0; i < l.Deliver.Count; i++)
            {
                if (l.Deliver[i].Result != ContractResult.Ok || l.Deliver[i].Delivered <= 0) l.DeliverFaults++;
                else l.Deliveries++;
            }

            l.Deliver.Clear();

            // Cierres del minuto, en orden: regla, crédito y recompensa.
            int closed = s.TotalFulfilled + s.TotalFailed + s.TotalAbandoned;
            int fresh = closed - l.Seen;
            double expectedDossiers = 0;
            for (int k = closed - l.Seen - 1; k >= 0; k--)
            {
                if (k >= s.Book.Count) continue;
                ContractClosure cl = s.Book[k];
                l.Closures++;
                if (!l.Runs.TryGetValue(cl.Serial, out ContractRun run))
                {
                    l.ClosureFaults++;
                    continue;
                }

                l.Runs.Remove(cl.Serial);
                ContractDefinition d = run.Definition;
                bool fulfilled = cl.End == ContractEnd.Fulfilled;
                bool ok;
                if (d.Goal == ContractGoal.Limit) ok = fulfilled ? cl.Minute == run.Deadline && run.Progress <= run.Amount + 1e-9 : run.Progress > run.Amount && cl.Minute <= run.Deadline;
                else ok = fulfilled ? run.Progress >= run.Amount - 1e-9 && cl.Minute <= run.Deadline : cl.Minute == run.Deadline && run.Progress < run.Amount;
                // Los del sistema cierran en el minuto del ciclo; una entrega completa, en el de su orden (al principio del paso).
                if (!ok || (cl.Minute != now && cl.Minute != now - 1)) l.ClosureFaults++;
                int expected = ContractState.Clamp(cl.CreditBefore + (fulfilled ? d.Credit : -d.Penalty));
                if (cl.CreditBefore != l.LastCredit || cl.CreditAfter != expected) l.CreditFaults++;
                l.LastCredit = cl.CreditAfter;
                if (fulfilled)
                {
                    ItemBundle reward = ContractState.RewardOf(d, run.RewardFactor);
                    for (int i = 0; i < reward.Count; i++)
                    {
                        if (reward[i].Item == dossiers) expectedDossiers += reward[i].Amount;
                    }

                    if (reward.Count > 0 && cl.Received.Length == 0) l.RewardFaults++;
                }

                l.Actions.Add(d.Abbr + (fulfilled ? " CUM" : cl.End == ContractEnd.Failed ? " INC" : " RES"));
            }

            l.Seen = closed;
            if (fresh > 0 && expectedDossiers > 0 && Math.Abs(eco.Base.Get(dossiers) - held - expectedDossiers) > 1e-9) l.RewardFaults++;
            if (s.Credit != l.LastCredit && l.LastCredit >= 0) l.CreditFaults++;
            foreach (ContractRun r in s.Active) l.Runs[r.Serial] = r;

            // Pliego del minuto: elegibilidad, orden y cantidad.
            if (s.Started && s.LastPliegoDay >= 0 && now == s.LastPliegoDay * 1440L + s.Office.PliegoMinute && l.Pliegos < s.Pliegos)
            {
                l.Pliegos++;
                int day = s.LastPliegoDay;
                if (now % 1440 != s.Office.PliegoMinute || day < s.Office.StartDay || s.Pliegos != l.Pliegos) l.PliegoFaults++;
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < s.Offers.Count; i++)
                {
                    ContractOffer o = s.Offers[i];
                    ContractDefinition d = o.Definition;
                    if (!seen.Add(o.Id) || o.IssuedAt != now || o.ExpiresAt != now + 1440 || Math.Abs(o.Amount - ContractState.AmountFor(d, day)) > 1e-9) l.EligibleFaults++;
                    if (d.MinDay > day || (d.Unlock.Length > 0 && !g.Context.Services.Get<Progression.Unlocks.UnlockState>().IsUnlocked(d.Unlock)) || s.FindActive(o.Id) != null || s.ReadyAt(o.Id) > now)
                    {
                        l.EligibleFaults++;
                    }

                    if (i > 0 && s.Offers[i - 1].Definition.Order > d.Order) l.EligibleFaults++;
                }

                int left = s.Catalog.ContractList.Count(d => s.Eligible(d, day, now));
                if (s.Offers.Count > s.OfferCount || (s.Offers.Count < s.OfferCount && left > 0)) l.EligibleFaults++;
                l.Days.Add((day, s.Credit, s.TotalFulfilled, s.TotalFailed + s.TotalAbandoned, eco.Base.Get(dossiers)));
            }

            // Medidas: en el registro mientras rigen.
            if (s.Started && now % 60 == 0)
            {
                foreach (ContractDefinition d in s.Catalog.ContractList)
                {
                    for (int f = 0; f < 2; f++)
                    {
                        bool fail = f == 1;
                        if ((fail ? d.FailEffects.Count : d.Effects.Count) == 0) continue;
                        l.MeasureChecks++;
                        ContractMeasure me = s.FindMeasure(d, fail);
                        string src = ContractState.SourceOf(d, fail);
                        bool has = g.Context.Modifiers.HasSource(src);
                        if (has != (me != null)) l.MeasureFaults++;
                        if (me != null && (me.Until <= now || g.Context.Modifiers.GetSource(src).Count != (fail ? d.FailEffects.Count : d.Effects.Count))) l.MeasureFaults++;
                    }
                }
            }

            if (tabs && minute % 360 == 45)
            {
                ulong hash = g.ComputeStateHash();
                l.Tab.Refresh(g);
                l.Refreshes++;
                if (hash != g.ComputeStateHash()) l.ReadOnlyBreaks++;
                if (l.Tab.Visible && (l.Tab.Offers.Count != s.Offers.Count || l.Tab.Runs.Count != s.Active.Count || l.Tab.Measures.Count != s.Measures.Count
                                      || l.Tab.CreditText != "CRÉDITO ANTE EL ALTO MANDO " + s.Credit + "/100"))
                {
                    l.PanelFaults++;
                }
            }
        }

        /// <summary>Cifra de cada contador de contrato en este minuto, para estimar el ritmo de las últimas 24 h.</summary>
        private static void TakeSnapshot(GameManager g, ContractState s, ContractLedger l)
        {
            foreach (ContractDefinition d in s.Catalog.ContractList)
            {
                if (d.Counter.Length > 0) l.Snapshot[d.Counter] = g.Context.Counters.Get(d.Counter);
            }
        }

        /// <summary>
        /// Plana mayor de la línea CONTRATOS: acepta en orden lo que estima cumplible con el ritmo de las 24 h anteriores
        /// (cifra con un 5 % de margen; límite si el contador no subió; entrega si Base Central ya lo tiene).
        /// </summary>
        private static void ContractPolicy(GameManager g, ContractState s, ContractLedger l)
        {
            l.LastPliegoDay = s.LastPliegoDay;
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            int free = s.FreeSlots;
            foreach (ContractOffer o in s.Offers)
            {
                ContractDefinition d = o.Definition;
                bool take;
                if (d.Goal == ContractGoal.Deliver) take = eco.Base.Get(d.Item) >= o.Amount;
                else
                {
                    double rate = g.Context.Counters.Get(d.Counter) - (l.Snapshot.TryGetValue(d.Counter, out double v) ? v : 0);
                    double expected = rate * d.Hours / 24.0;
                    take = d.Goal == ContractGoal.Reach ? expected >= o.Amount * 1.05 : expected <= o.Amount;
                }

                if (!take || free == 0)
                {
                    l.Declined++;
                    continue;
                }

                free--;
                var cmd = new AcceptContractCommand(o.Id);
                l.Pending.Add(cmd);
                g.Enqueue(cmd);
            }

            TakeSnapshot(g, s, l);
        }
    }
}
