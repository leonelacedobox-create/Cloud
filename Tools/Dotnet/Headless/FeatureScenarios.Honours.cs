using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat.Cadre;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Honours;
using Retaguardia.Combat.Threat;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy.Personnel;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int HonDays = 7;
        private const int HonTwinSave = 3 * 1440 + 430;

        /// <summary>Lo que se mide de una campaña del escenario de recompensas.</summary>
        private sealed class HonoursLedger
        {
            public readonly DoctrineLedger Doc = new DoctrineLedger();
            public readonly HonoursModel Tab = new HonoursModel();
            public bool DismissAll;
            public int Hours, Juntas, JuntaFaults, QuotaFaults, ThresholdFaults, MoraleFaults, FateFaults, RightFaults, BookFaults, Dismissed, Refreshes, ReadOnlyBreaks;
            public long LastJunta = -1, FirstMinute = -1;
            public int TiersFirst = -1, SourcesFirst = -1;
            public double RewardFirst = -1;

            /// <summary>Moral de cada escuadra por hora (hora × 1000 + escuadra).</summary>
            public readonly Dictionary<long, double> Morale = new Dictionary<long, double>();

            /// <summary>Horas-escuadra con condecorados que dan moral.</summary>
            public readonly List<long> Decorated = new List<long>();
        }

        /// <summary>
        /// 0.0.64: hitos y medallas. Dos campañas encadenadas de 7 días con la conducción del escenario de doctrina; el
        /// frente combate solo. Una línea CONTROL con la misma semilla en la que el mando desestima cada propuesta.
        /// Comprueba la junta de las 1900 una vez por jornada, el cupo de cada condecoración, las propuestas sobre su umbral,
        /// la Medalla de Herido por derecho, el término de moral de los condecorados recalculado hora a hora con su tope, la
        /// ventaja de moral frente a CONTROL, la suerte de los condecorados, el libro de hitos cerrado en la primera campaña
        /// y abierto con el repliegue (grados del servicio, expedientes y efectos), las menciones con su condición, el legado
        /// (libro de honor, totales y condecoraciones del cuadro de veteranos), una gemela de la segunda campaña, la pestaña
        /// HONORES y el coste.
        /// </summary>
        private static void Honours(Report report, ulong seed)
        {
            GameManager a1 = Program.CreateGame(seed);
            a1.Start();
            GameManager c1g = Program.CreateGame(seed);
            c1g.Start();
            int tps = a1.Config.TicksPerSecond;
            var h1 = new HonoursLedger();
            var hc = new HonoursLedger { DismissAll = true };
            for (int minute = 1; minute <= HonDays * 1440; minute++)
            {
                HonMinute(a1, minute, h1, tps, true);
                HonMinute(c1g, minute, hc, tps, false);
            }

            HonoursState s1 = a1.Context.Services.Get<HonoursState>(), sc = c1g.Context.Services.Get<HonoursState>();
            ThreatState t1 = a1.Context.Services.Get<ThreatState>();
            HonourDefinition cmc = s1.MedalOf(HonourDeed.Engagements), cg = s1.MedalOf(HonourDeed.Horde), mhc = s1.MedalOf(HonourDeed.Wounded), cmb = s1.MedalOf(HonourDeed.Service);
            int awarded1 = s1.CampaignAwarded, rollAwarded1 = s1.TotalAwarded;
            string awardedText = string.Join(" · ", s1.Medals.Select(m => m.Abbr + " " + s1.AwardedOf(m) + (m.Automatic ? string.Empty : "/" + m.Quota)));
            double hordesRepelled = a1.Context.Counters.Get(HonoursState.HordesCounter);
            bool cross = hordesRepelled <= 0 || s1.TotalOf(cg) + s1.PendingOf(cg) > 0;
            bool deeds1 = s1.TotalOf(cmc) + s1.PendingOf(cmc) > 0 && s1.AwardedOf(cmb) > 0 && cross && h1.ThresholdFaults == 0 && h1.RightFaults == 0 && hc.RightFaults == 0;
            bool control = sc.AwardedOf(cmc) == 0 && sc.AwardedOf(cmb) == 0 && sc.AwardedOf(cg) == 0 && hc.Dismissed > 0 && sc.Proposals.Count == 0;
            double ownMorale = 0, ctlMorale = 0;
            int pairs = 0;
            foreach (long key in h1.Decorated)
            {
                double mine, other;
                if (!h1.Morale.TryGetValue(key, out mine) || !hc.Morale.TryGetValue(key, out other)) continue;
                ownMorale += mine;
                ctlMorale += other;
                pairs++;
            }

            if (pairs > 0)
            {
                ownMorale /= pairs;
                ctlMorale /= pairs;
            }

            // Lo que el libro debe inscribir al abrir la campaña 2: los grados que alcanzó el servicio en la campaña 1.
            var expectTier = new Dictionary<string, int>();
            double expectReward = 0;
            foreach (MilestoneProgress m in s1.Milestones)
            {
                if (m.Definition.Scope != MilestoneScope.Service) continue;
                double value = s1.ValueOf(m);
                int tier = m.Definition.Tiers.Count(t => value >= t.At - 1e-9);
                expectTier[m.Definition.Id] = tier;
                for (int k = 0; k < tier; k++) expectReward += m.Definition.Tiers[k].Reward;
            }

            CadreState cad1 = a1.Context.Services.Get<CadreState>();
            var proposal = new List<CadreCandidate>();
            var mine1 = new List<Decoration>();
            int expectInherited = 0;
            foreach (CadreKind kind in new[] { CadreKind.Front, CadreKind.Rear })
            {
                cad1.Proposal(kind, proposal);
                foreach (CadreCandidate c in proposal.Where(c => c.Selected))
                {
                    s1.DecorationsOf(kind == CadreKind.Front ? HonourSide.Front : HonourSide.Rear, c.Serial, mine1);
                    expectInherited += mine1.Count(d => d.Serving);
                }
            }

            RegroupOutcome o1 = PrsRegroup(a1);
            a1.Dispose();
            c1g.Dispose();
            if (!o1.Executed)
            {
                report.Check("HONORES: repliegue de la campaña 1 ejecutado", false);
                o1.Game?.Dispose();
                return;
            }

            // Campaña 2 con gemela archivada tras el repliegue y guardada de nuevo el día 3.
            GameManager a2 = o1.Game;
            HonoursState s2 = a2.Context.Services.Get<HonoursState>();
            var saves0 = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            saves0.Save(a2, SaveReason.Regroup);
            LoadOutcome load0 = saves0.Load(cfg => Program.CreateGameUnstarted(cfg), a2.Config);
            GameManager w2 = load0.Game;
            bool twinStart = load0.Status == LoadStatus.Loaded && load0.Warnings.Count == 0 && w2 != null && w2.ComputeStateHash() == a2.ComputeStateHash();
            var h2 = new HonoursLedger();
            var hw = new HonoursLedger();
            bool twinMid = false;
            string twinState = string.Empty;
            bool opened = false;
            for (int minute = 1; minute <= HonDays * 1440; minute++)
            {
                HonMinute(a2, minute, h2, tps, true);
                if (minute == 1)
                {
                    opened = s2.BookOpen && s2.Milestones.Where(m => m.Definition.Scope == MilestoneScope.Service).All(m =>
                                 {
                                     int want;
                                     return expectTier.TryGetValue(m.Definition.Id, out want) && m.Tier == want && m.TierCampaigns.Take(m.Tier).All(c => c == 2)
                                            && (m.Tier == 0 || m.Definition.Effects.Count == 0 || a2.Context.Modifiers.HasSource(HonoursState.Source(m.Definition)));
                                 })
                             && Math.Abs(s2.TotalReward - expectReward) < 1e-9 && s2.TiersReached() == expectTier.Values.Sum();
                }

                if (w2 != null) HonMinute(w2, minute, hw, tps, false);
                if (minute != HonTwinSave || w2 == null) continue;
                var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                saves.Save(w2, SaveReason.Manual);
                LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), w2.Config);
                HonoursState lh = load.Game != null ? load.Game.Context.Services.Get<HonoursState>() : null;
                twinMid = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0 && lh != null && lh.Proposals.Count == s2.Proposals.Count
                          && lh.Decorations.Count == s2.Decorations.Count && lh.TiersReached() == s2.TiersReached() && load.Game.ComputeStateHash() == a2.ComputeStateHash();
                twinState = lh != null ? lh.Decorations.Count + " CONDECORACIONES · " + lh.Proposals.Count + " PROPUESTAS · " + lh.TiersReached() + " GRADOS" : "CARGA " + load.Status;
                w2.Dispose();
                w2 = load.Game;
            }

            bool twinEnd = w2 != null && w2.ComputeStateHash() == a2.ComputeStateHash();
            w2?.Dispose();
            bool legacy = s2.Campaign == 2 && s2.Inherited == expectInherited && s2.TotalAwarded == rollAwarded1 + s2.CampaignAwarded
                          && s2.Roll.Count == Math.Min(s2.Board.Roll, s2.TotalAwarded) && s2.Decorations.Count(d => d.Inherited) == expectInherited
                          && s2.Decorations.Where(d => d.Inherited).All(d => d.Campaign == 1);
            bool mentions = s2.Milestones.Where(m => m.Definition.Scope == MilestoneScope.Campaign).All(m =>
                m.EarnedNow ? s2.ValueOf(m) >= m.Definition.Tiers[0].At - 1e-9 : s2.ValueOf(m) < m.Definition.Tiers[0].At - 1e-9 || !s2.GuardHolds(m));
            int mentions2 = s2.CampaignMentions;

            Line("CAMPAÑA 1: CONCEDIDAS " + awarded1 + " (" + awardedText + ") · PROPUESTAS PENDIENTES " + s1.Proposals.Count + " · CONDECORADOS CAÍDOS " + s1.FallenDecorated
                 + " · HORDAS RECHAZADAS " + HonoursState.Number(hordesRepelled) + " DE " + t1.TotalHordes);
            HonourProposal firstCmc = s1.Proposals.Where(p => p.Medal == cmc).OrderBy(p => p.Raised).FirstOrDefault();
            Line("   PROPUESTAS DE CMC: " + s1.PendingOf(cmc) + " PENDIENTES AL CIERRE" + (firstCmc != null ? " (LA PRIMERA " + HonoursState.When(firstCmc.Raised) + ")" : string.Empty)
                 + " · PROPUESTAS DE CMB PENDIENTES " + s1.PendingOf(cmb));
            Line("   CONTROL (TODA PROPUESTA DESESTIMADA): " + hc.Dismissed + " DESESTIMADAS · SOLO LAS DE DERECHO: " + sc.AwardedOf(mhc) + " MHC");
            Line("   MORAL MEDIA DE LAS ESCUADRAS CON CONDECORADOS: " + ownMorale.ToString("0.0", CultureInfo.InvariantCulture) + " (LAS MISMAS EN CONTROL "
                 + ctlMorale.ToString("0.0", CultureInfo.InvariantCulture) + ") EN " + pairs + " HORAS-ESCUADRA");
            foreach (string line in h1.Tab.Roll.Take(4)) Line("   LIBRO DE HONOR: " + line);
            Line("CAMPAÑA 2 AL ABRIR: " + h2.TiersFirst + " GRADOS INSCRITOS · " + HonoursState.Number(h2.RewardFirst) + " EXPEDIENTES DE HITOS · " + h2.SourcesFirst
                 + " EFECTOS EN VIGOR · " + s2.Inherited
                 + " CONDECORACIONES HEREDADAS CON EL CUADRO (" + expectInherited + " PREVISTAS)");
            Line("CAMPAÑA 2 AL CIERRE: " + s2.TiersReached() + " GRADOS DE SERVICIO EN VIGOR");
            foreach (MilestoneProgress m in s2.Milestones.Where(m => m.Tier > 0))
                Line("   " + m.Definition.Name + " · GRADO " + HonoursState.Roman(m.Tier) + " (" + HonoursState.Number(s2.ValueOf(m)) + " " + m.Definition.Label + ") · "
                     + m.Definition.Legend);
            Line("   CONCEDIDAS " + s2.CampaignAwarded + " · EN TODAS LAS CAMPAÑAS " + s2.TotalAwarded + " · MENCIONES " + mentions2 + " · LIBRO DE HONOR "
                 + s2.Roll.Count + " ASIENTOS");
            Line("PESTAÑA HONORES (CAMPAÑA 2): " + h2.Tab.HeaderText + " · " + h2.Tab.SummaryText);
            Line("   " + h2.Tab.MoraleText);
            Line("   " + h2.Tab.MilestonesText);
            Line("GEMELA DE LA CAMPAÑA 2 GUARDADA DE NUEVO EN EL MIN " + HonTwinSave + ": " + twinState);

            report.Check("JUNTA: una sola junta por jornada a las 1900 en cada campaña y ninguna a otra hora",
                h1.Juntas == HonDays && h2.Juntas == HonDays && hc.Juntas == HonDays && h1.JuntaFaults + h2.JuntaFaults + hc.JuntaFaults == 0);
            report.Check("CUPO: ninguna condecoración pasa de su cupo en la campaña y la de herido se concede sin cupo",
                h1.Hours > 0 && h1.QuotaFaults + h2.QuotaFaults + hc.QuotaFaults == 0 && (s1.AwardedOf(mhc) == 0 || s1.QuotaLeft(mhc) == int.MaxValue));
            report.Check("HECHOS: cruces por combates en línea y por días en el oficio sobre su umbral, cruz de guerra tras horda rechazada y medalla de herido por derecho a cada herido que vuelve",
                deeds1);
            report.Check("CONTROL: el mando desestima cada propuesta, que no se vuelve a proponer, y solo recibe las de derecho", control);
            report.Check("MORAL: el término de los condecorados de cada escuadra y de la retaguardia, recalculado cada hora, con su tope",
                h1.MoraleFaults + h2.MoraleFaults + hc.MoraleFaults == 0 && pairs > 0);
            report.Check("VENTAJA: las escuadras con condecorados tienen más moral que las mismas en CONTROL", pairs > 0 && ownMorale > ctlMorale);
            report.Check("SUERTE: cada condecorado que causa baja deja de dar moral con su suerte en la relación; los que sirven están en plaza",
                h1.FateFaults + h2.FateFaults + hc.FateFaults == 0);
            report.Check("LIBRO CERRADO: en la campaña 1 se lleva la cuenta del servicio sin grados, efectos ni expedientes de hitos",
                h1.BookFaults == 0 && hc.BookFaults == 0 && s1.TiersReached() == 0 && s1.TotalReward == 0);
            report.Check("LIBRO ABIERTO: la campaña 2 inscribe en su primer minuto los grados alcanzados en el servicio, con sus expedientes y sus efectos en vigor",
                opened && expectTier.Values.Sum() > 0);
            report.Check("MENCIONES: cada mención de campaña se gana una vez si se alcanza su cifra con la condición cumplida", mentions);
            report.Check("LEGADO: el libro de honor y los totales pasan con el repliegue, el cupo se renueva y las condecoraciones del cuadro de veteranos pasan con sus hombres",
                legacy && h2.QuotaFaults == 0);
            report.Check("HONORES: gemela de la campaña 2 archivada tras el repliegue y guardada de nuevo el día 3, idéntica hasta el final",
                twinStart && twinMid && twinEnd);
            report.Check("PESTAÑA HONORES: junta, cupos, propuestas, condecorados e hitos sin alterar la partida",
                h1.Refreshes > 0 && h2.Refreshes > 0 && h1.ReadOnlyBreaks + h2.ReadOnlyBreaks == 0 && h2.Tab.Visible && h2.Tab.Quotas.Count == s2.Medals.Count
                && h2.Tab.Milestones.Count == s2.Milestones.Count);

            // Coste: seis horas más de la campaña 2, tras calentar.
            for (int minute = HonDays * 1440 + 1; minute <= HonDays * 1440 + 60; minute++) HonMinute(a2, minute, h2, tps, false);
            long measured = 6L * 60 * tps;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            a2.Step(measured);
            watch.Stop();
            double us = watch.Elapsed.TotalMilliseconds * 1000.0 / measured, perCycle = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            var model = new HonoursModel();
            var refresh = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) model.Refresh(a2);
            refresh.Stop();
            double ms = refresh.Elapsed.TotalMilliseconds / 20;
            Line("COSTE CON LA JUNTA DE RECOMPENSAS: " + us.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + perCycle.ToString("0.0", CultureInfo.InvariantCulture)
                 + " B/CICLO · REFRESCO DE LA PESTAÑA " + ms.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
            report.Check("HONORES: coste estable (< 45 µs y < 128 B por ciclo; pestaña < 10 ms)", us < 45 && perCycle < 128 && ms < 10);
            a2.Dispose();
        }

        /// <summary>Un minuto: órdenes de CONTROL, conducción de doctrina y medidas de la junta y del libro.</summary>
        private static void HonMinute(GameManager g, int minute, HonoursLedger l, int tps, bool tabs)
        {
            HonoursState s = g.Context.Services.Get<HonoursState>();
            if (l.DismissAll)
            {
                foreach (HonourProposal p in s.Proposals)
                {
                    g.Enqueue(new HonourOrderCommand(p.Id, HonourAction.Dismiss));
                    l.Dismissed++;
                }
            }

            DocMinute(g, minute, l.Doc, tps, false);
            long now = s.Now;
            if (l.FirstMinute < 0)
            {
                l.FirstMinute = now;
                l.TiersFirst = s.TiersReached();
                l.RewardFirst = s.TotalReward;
                l.SourcesFirst = s.Milestones.Count(m => g.Context.Modifiers.HasSource(HonoursState.Source(m.Definition)));
            }

            if (s.LastJunta != l.LastJunta)
            {
                l.LastJunta = s.LastJunta;
                l.Juntas++;
                if (now % 1440 != s.Board.Minute) l.JuntaFaults++;
            }

            if (!s.BookOpen && (s.TiersReached() > 0 || s.TotalReward > 0 || s.CampaignMentions > 0
                                || s.Milestones.Any(m => g.Context.Modifiers.HasSource(HonoursState.Source(m.Definition)))))
                l.BookFaults++;

            if (now % 60 == 0)
            {
                l.Hours++;
                HonHour(g, s, l, now);
            }

            if (tabs && minute % 60 == 50)
            {
                ulong hash = g.ComputeStateHash();
                l.Tab.Refresh(g);
                l.Refreshes++;
                if (hash != g.ComputeStateHash()) l.ReadOnlyBreaks++;
            }
        }

        private static void HonHour(GameManager g, HonoursState s, HonoursLedger l, long now)
        {
            GarrisonState garrison = s.Garrison;
            RearPersonnelState rear = s.Rear;
            foreach (HonourDefinition m in s.Medals)
                if (!m.Automatic && s.AwardedOf(m) > m.Quota) l.QuotaFaults++;
            foreach (HonourProposal p in s.Proposals)
                if ((p.Medal.Deed == HonourDeed.Engagements || p.Medal.Deed == HonourDeed.Service) && p.Merit < p.Medal.Threshold - 1e-9) l.ThresholdFaults++;

            HonourDefinition wound = s.MedalOf(HonourDeed.Wounded);
            foreach (CasualtyRecord r in garrison.Register)
                if (wound != null && r.Kind == CasualtyKind.Wounded && r.Returned && garrison.BySerial(r.Serial) != null && !s.Holds(wound, r.Serial)) l.RightFaults++;

            // Término de moral recalculado desde las condecoraciones.
            var bySquad = new Dictionary<Squad, double>();
            double rearSum = 0;
            foreach (Decoration d in s.Decorations)
            {
                if (d.Medal.Side == HonourSide.Front)
                {
                    Soldier x = garrison.BySerial(d.Serial);
                    if (d.Serving && x == null) l.FateFaults++;
                    if (!d.Serving && x != null && d.Fate != HonourFate.Serving) l.FateFaults++;
                    if (d.Fate == HonourFate.Fallen && !garrison.Register.Any(r => r.Serial == d.Serial && r.Kind == CasualtyKind.Killed) && garrison.Register.Count < GarrisonState.RegisterCap)
                        l.FateFaults++;
                    if (!d.Serving || d.Medal.Morale <= 0 || x == null || x.Squad == null) continue;
                    double v;
                    bySquad.TryGetValue(x.Squad, out v);
                    bySquad[x.Squad] = v + d.Medal.Morale;
                }
                else
                {
                    bool present = rear != null && rear.BySerial(d.Serial) != null;
                    if (d.Serving != present) l.FateFaults++;
                    if (d.Serving && present && d.Medal.Morale > 0) rearSum += d.Medal.Morale;
                }
            }

            long hour = now / 60;
            foreach (Squad q in garrison.Squads)
            {
                double want;
                bySquad.TryGetValue(q, out want);
                want = Math.Min(s.Board.SquadCap, want);
                if (Math.Abs(s.SquadHonour(q) - want) > 1e-9) l.MoraleFaults++;
                long key = hour * 1000 + q.Id;
                l.Morale[key] = q.Morale;
                if (want > 1e-9) l.Decorated.Add(key);
            }

            if (Math.Abs(s.RearHonour() - Math.Min(s.Board.RearCap, rearSum)) > 1e-9) l.MoraleFaults++;
        }
    }
}
