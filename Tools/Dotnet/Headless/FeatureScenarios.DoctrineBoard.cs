using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;
using Retaguardia.Presentation;
using Retaguardia.Progression.Doctrine;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int BoardDays = 10;
        private const int BoardTwinSave = 5 * 1440 + 300;
        private const int BoardGrant = 24;

        /// <summary>Lo que se mide de una campaña del escenario del cuadro de mando.</summary>
        private sealed class BoardLedger
        {
            public readonly ResearchLedger Drive = new ResearchLedger(true);
            public readonly DoctrineBoardModel Tab = new DoctrineBoardModel();
            public bool Follow;
            public long StartedAt = -1, ConstitutedAt = -1, EntrySequence;
            public int EntryFaults;
            public int Cuts, CutFaults, SourceFaults, PermanentFaults, Reports, ReportFaults, SeriesFaults;
            public int Followed, FollowFaults, WeakestFaults, Drafts, Adoptions, ChangeChecks, ChangeFaults, Refreshes, ReadOnlyBreaks, PanelFaults;
            public int CatalogDrafts, CatalogAdoptions;
            public FollowBoardRecommendationCommand Pending;
            public readonly List<string> Actions = new List<string>();
            public readonly List<(int Day, double Index, double Weakest, double Dependence)> Days = new List<(int, double, double, double)>();
        }

        /// <summary>
        /// 0.0.68: cuadro de mando doctrinal. Una campaña de 10 días con la conducción del escenario de investigación y una
        /// asignación inicial de 24 expedientes de doctrina al archivo. La línea CUADRO atiende cada hora (a las y 05) la
        /// recomendación del cuadro; la línea CATÁLOGO, con la misma semilla, redacta por orden del catálogo y adopta la
        /// primera norma pagable del árbol. Comprueba la entrada en servicio con la oficina, el corte de cada hora contra los
        /// modificadores en vigor (fuentes, ganancia total y parte permanente rehecha fuente a fuente), los cambios con causa
        /// de cada expediente codificado y de cada norma adoptada, que cada recomendación empieza por el área más débil que
        /// tiene medida, el parte de las 0800 con su serie, la ventaja de seguir el cuadro, una gemela de CUADRO guardada el
        /// día 5, la pestaña DOCTRINA y el coste.
        /// </summary>
        private static void DoctrineBoard(Report report, ulong seed)
        {
            GameManager a = Program.CreateGame(seed);
            a.Start();
            GameManager c = Program.CreateGame(seed);
            c.Start();
            GameManager w = Program.CreateGame(seed);
            w.Start();
            int tps = a.Config.TicksPerSecond;
            var la = new BoardLedger { Follow = true };
            var lc = new BoardLedger();
            var lw = new BoardLedger { Follow = true };
            bool twinLoaded = false;
            string twinState = string.Empty;
            for (int minute = 1; minute <= BoardDays * 1440; minute++)
            {
                BoardMinute(a, minute, la, tps, true);
                BoardMinute(c, minute, lc, tps, false);
                if (w != null) BoardMinute(w, minute, lw, tps, false);
                if (minute != BoardTwinSave || w == null) continue;
                var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                saves.Save(w, SaveReason.Manual);
                LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), w.Config);
                DoctrineBoardState lb = load.Game != null ? load.Game.Context.Services.Get<DoctrineBoardState>() : null;
                DoctrineBoardState ab = a.Context.Services.Get<DoctrineBoardState>();
                twinLoaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0 && lb != null && lb.Started && lb.Series.Count == ab.Series.Count
                             && lb.TotalChanges == ab.TotalChanges && lb.RecommendationId == ab.RecommendationId
                             && load.Game.ComputeStateHash() == w.ComputeStateHash() && w.ComputeStateHash() == a.ComputeStateHash();
                twinState = lb != null
                    ? "ÍNDICE " + DoctrineBoardState.Points(lb.Index) + " · " + lb.Series.Count + " DÍAS DE SERIE · " + lb.TotalChanges + " CAMBIOS · RECOMENDACIÓN " + (lb.RecommendationId.Length > 0 ? lb.RecommendationId : "NINGUNA")
                    : "CARGA " + load.Status;
                w.Dispose();
                w = load.Game;
            }

            bool twinEnd = w != null && w.ComputeStateHash() == a.ComputeStateHash();
            DoctrineBoardState sa = a.Context.Services.Get<DoctrineBoardState>(), sc = c.Context.Services.Get<DoctrineBoardState>();
            DoctrineState da = a.Context.Services.Get<DoctrineState>(), dc = c.Context.Services.Get<DoctrineState>();
            DoctrineTreeState ta = a.Context.Services.Get<DoctrineTreeState>(), tc = c.Context.Services.Get<DoctrineTreeState>();

            Line("ENTRADA EN SERVICIO: OFICINA CONSTITUIDA " + RearPersonnelWhen(la.ConstitutedAt) + " · CUADRO " + RearPersonnelWhen(la.StartedAt) + " · "
                 + sa.Indicators.Count + " INDICADORES EN " + sa.Areas.Count + " ÁREAS · " + sa.Origins.Count + " ORÍGENES · " + sa.SourceTotal + " FUENTES EN EL ÚLTIMO CORTE");
            Line("CORTES COMPROBADOS: " + la.Cuts + " (CUADRO) · " + lc.Cuts + " (CATÁLOGO) · FALLOS " + (la.CutFaults + lc.CutFaults) + " DE GANANCIA · "
                 + (la.SourceFaults + lc.SourceFaults) + " DE FUENTES · " + (la.PermanentFaults + lc.PermanentFaults) + " DE PARTE PERMANENTE");
            Line("CUADRO: " + la.Followed + " RECOMENDACIONES ATENDIDAS (" + la.Drafts + " REDACCIONES, " + la.Adoptions + " NORMAS) · " + string.Join(" → ", la.Actions));
            Line("CATÁLOGO: " + lc.CatalogDrafts + " REDACCIONES, " + lc.CatalogAdoptions + " NORMAS · " + string.Join(" → ", lc.Actions));
            Line("CAMBIOS CON CAUSA: CUADRO " + sa.TotalChanges + " · CATÁLOGO " + sc.TotalChanges + " · COMPROBADOS " + (la.ChangeChecks + lc.ChangeChecks) + " (FALLOS " + (la.ChangeFaults + lc.ChangeFaults) + ")");
            Line("  ÚLTIMO CAMBIO DE CUADRO: " + (sa.Changes.Count > 0 ? RearPersonnelWhen(sa.Changes[0].Minute) + " · " + sa.Changes[0].Text : "NINGUNO"));
            Line(string.Format(CultureInfo.InvariantCulture, "{0,-4} {1,18} {2,18}", "DÍA", "CUADRO ÍND/DÉBIL", "CATÁLOGO ÍND/DÉBIL"));
            for (int i = 0; i < la.Days.Count; i++)
            {
                var x = la.Days[i];
                var y = i < lc.Days.Count ? lc.Days[i] : (x.Day, 0.0, 0.0, 0.0);
                Line(string.Format(CultureInfo.InvariantCulture, "D+{0,-2} {1,12:0.0} / {2,4:0.0} {3,12:0.0} / {4,4:0.0}", x.Day, x.Index, x.Weakest, y.Item2, y.Item3));
            }

            Line("CIERRE CUADRO: ÍNDICE " + DoctrineBoardState.Points(sa.Index) + " (" + sa.AreasText() + ") · PERMANENTE " + DoctrineBoardState.Percent(sa.PermanentShare) + " · CAMPAÑA "
                 + DoctrineBoardState.Percent(sa.CampaignShare) + " · TRANSITORIA " + DoctrineBoardState.Percent(sa.Dependence) + " · " + da.CodifiedCount() + " CODIFICADOS · " + ta.RanksAdopted() + " RANGOS");
            Line("CIERRE CATÁLOGO: ÍNDICE " + DoctrineBoardState.Points(sc.Index) + " (" + sc.AreasText() + ") · PERMANENTE " + DoctrineBoardState.Percent(sc.PermanentShare) + " · CAMPAÑA "
                 + DoctrineBoardState.Percent(sc.CampaignShare) + " · TRANSITORIA " + DoctrineBoardState.Percent(sc.Dependence) + " · " + dc.CodifiedCount() + " CODIFICADOS · " + tc.RanksAdopted() + " RANGOS");
            Line("ÚLTIMO PARTE: " + sa.LastReport);
            Line("GEMELA (D+5 05:00): " + twinState + " · " + (twinLoaded ? "CARGADA IDÉNTICA" : "DISTINTA") + " · AL CIERRE " + (twinEnd ? "IDÉNTICA" : "DISTINTA"));

            report.Check("CUADRO: entra en servicio en el minuto en que se constituye la oficina, con un solo parte de entrada y un corte por hora",
                la.StartedAt >= 0 && la.StartedAt == la.ConstitutedAt && lc.StartedAt == lc.ConstitutedAt && la.Cuts >= 24 * (BoardDays - 3)
                && la.EntryFaults + lc.EntryFaults == 0 && la.EntrySequence > 0 && lc.EntrySequence > 0);
            report.Check("CORTE: cada hora, fuentes del registro, ganancia total de cada indicador y su parte permanente rehecha fuente a fuente por prefijo",
                la.CutFaults + lc.CutFaults == 0 && la.SourceFaults + lc.SourceFaults == 0 && la.PermanentFaults + lc.PermanentFaults == 0);
            report.Check("CAMBIOS: cada expediente codificado y cada norma adoptada que mueve un indicador deja su cambio en ese mismo minuto, con su origen como causa",
                la.ChangeChecks >= 3 && lc.ChangeChecks >= 3 && la.ChangeFaults + lc.ChangeFaults == 0 && sa.Changes.Count <= sa.Board.Changes);
            report.Check("RECOMENDACIÓN: cada orden atendida, siempre desde el área más débil que tiene medida al alcance",
                la.Followed >= 4 && la.Drafts >= 2 && la.Adoptions >= 2 && la.FollowFaults == 0 && la.WeakestFaults == 0 && sa.Adopted == la.Followed && sc.Adopted == 0);
            report.Check("PARTE DE LAS 0800: uno al día desde la entrada en servicio, con el índice del corte y un asiento de serie por día (7 como máximo)",
                la.Reports >= BoardDays - 3 && la.ReportFaults + lc.ReportFaults == 0 && la.SeriesFaults + lc.SeriesFaults == 0 && sa.Series.Count == Math.Min(7, la.Reports));
            BoardArea weakA = sa.Weakest(), weakC = sc.Weakest();
            report.Check("VENTAJA: siguiendo el cuadro, más índice doctrinal y un área más débil más alta que por orden del catálogo",
                sa.Index > sc.Index && weakA.Score > weakC.Score - 1e-9);
            report.Check("CUADRO: gemela guardada el día 5 e idéntica hasta el final", twinLoaded && twinEnd);
            DoctrineBoardModel m = la.Tab;
            m.Refresh(a);
            report.Check("PESTAÑA DOCTRINA: modo CUADRO DE MANDO con índice, serie, áreas, indicadores, orígenes y cambios sin alterar la partida",
                la.Refreshes > 0 && la.ReadOnlyBreaks == 0 && la.PanelFaults == 0 && m.Visible && m.Areas.Count == 4 && m.Areas.Sum(x => x.Indicators.Count) == 19
                && m.Origins.Count == 16 && m.Series.Count == sa.Series.Count && m.Changes.Count == sa.Changes.Count);

            // Coste: seis horas más de CUADRO con el cuadro en servicio.
            long measured = 6L * 60 * tps;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            a.Step(measured);
            watch.Stop();
            double us = watch.Elapsed.TotalMilliseconds * 1000.0 / measured, perCycle = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            var cut = System.Diagnostics.Stopwatch.StartNew();
            long cutBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++) sa.Cut(sa.CutMinute, false);
            cut.Stop();
            double cutUs = cut.Elapsed.TotalMilliseconds * 1000.0 / 100, cutB = (double)(GC.GetAllocatedBytesForCurrentThread() - cutBytes) / 100;
            var model = new DoctrineBoardModel();
            var refresh = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) model.Refresh(a);
            refresh.Stop();
            double ms = refresh.Elapsed.TotalMilliseconds / 20;
            Line("COSTE CON EL CUADRO DE MANDO: " + us.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + perCycle.ToString("0.0", CultureInfo.InvariantCulture)
                 + " B/CICLO · CORTE " + cutUs.ToString("0.0", CultureInfo.InvariantCulture) + " µS Y " + cutB.ToString("0", CultureInfo.InvariantCulture)
                 + " B · REFRESCO DEL MODO " + ms.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
            report.Check("CUADRO: coste estable (< 50 µs y < 128 B por ciclo; corte < 200 µs y < 256 B; refresco del modo < 10 ms)",
                us < 50 && perCycle < 128 && cutUs < 200 && cutB < 256 && ms < 10);
            a.Dispose();
            c.Dispose();
            w?.Dispose();
        }

        private static string RearPersonnelWhen(long minute) => minute < 0 ? "NUNCA" : Retaguardia.Economy.Personnel.RearPersonnelState.When(minute);

        private static void BoardMinute(GameManager g, int minute, BoardLedger l, int tps, bool tabs)
        {
            DoctrineState s = g.Context.Services.Get<DoctrineState>();
            DoctrineBoardState b = g.Context.Services.Get<DoctrineBoardState>();
            DoctrineTreeState t = g.Context.Services.Get<DoctrineTreeState>();
            if (minute == 1)
            {
                EconomyState eco = g.Context.Services.Get<EconomyState>();
                eco.Base.Add(eco.Catalog.Require("res.dossiers"), BoardGrant);
            }

            long next = s.Now + 1;
            int treeRanks = t.RanksAdopted();
            int[] ranks = t.Nodes.Select(n => n.Rank).ToArray();
            var codified = new HashSet<string>(s.Documents.Where(d => d.Codified).Select(d => d.Id), StringComparer.Ordinal);
            if (b.Open && next % 60 == 5) BoardPolicy(g, s, b, t, l);
            ResearchMinute(g, minute, l.Drive, tps, false);
            long now = s.Now;
            if (l.ConstitutedAt < 0 && s.Constituted) l.ConstitutedAt = now;
            if (l.StartedAt < 0 && b.Started)
            {
                l.StartedAt = now;
                Core.Logging.LogEntry entry = g.Log.FindLatestContaining("CUADRO DE MANDO DOCTRINAL EN SERVICIO");
                if (entry.IsValid) l.EntrySequence = entry.Sequence;
                else l.EntryFaults++;
            }
            else if (b.Started && now % 60 == 30)
            {
                // Un solo parte de entrada en la campaña: el último que hay en el diario es siempre el primero.
                Core.Logging.LogEntry entry = g.Log.FindLatestContaining("CUADRO DE MANDO DOCTRINAL EN SERVICIO");
                if (entry.IsValid && entry.Sequence != l.EntrySequence) l.EntryFaults++;
            }

            if (l.Pending != null)
            {
                FollowBoardRecommendationCommand f = l.Pending;
                l.Pending = null;
                if (f.Result != BoardResult.Ok) l.FollowFaults++;
                else
                {
                    l.Followed++;
                    bool node = t.RanksAdopted() > treeRanks;
                    if (node) l.Adoptions++;
                    else l.Drafts++;
                    l.Actions.Add((node ? "ARB " : "DOC ") + f.FollowedId.Substring(4));
                }
            }

            // Cambios con causa: cada expediente codificado y cada norma adoptada en este minuto.
            foreach (DoctrineDocument d in s.Documents)
            {
                if (!d.Codified || codified.Contains(d.Id)) continue;
                CheckChange(b, l, d.Definition.Effects, 1, now, "EXPEDIENTES DE DOCTRINA");
            }

            for (int i = 0; i < t.Nodes.Count; i++)
            {
                if (t.Nodes[i].Rank > ranks[i]) CheckChange(b, l, t.Nodes[i].Definition.Effects, 1, now, "ÁRBOL PERMANENTE");
            }

            if (b.Started && now % 60 == 0 && b.CutMinute == now) CheckCut(g, b, l);
            if (b.Started && now % 1440 == b.Board.ReportHour * 60 && b.LastReportDay == (int)(now / 1440))
            {
                l.Reports++;
                Core.Logging.LogEntry e = g.Log.FindLatestContaining("PARTE DEL CUADRO DE MANDO DOCTRINAL " + Retaguardia.Economy.Personnel.RearPersonnelState.When(now) + ": ÍNDICE DOCTRINAL "
                                                                    + DoctrineBoardState.Points(b.Index));
                if (!e.IsValid || e.Message != b.LastReport) l.ReportFaults++;
                BoardDay day = b.Series.Count > 0 ? b.Series[b.Series.Count - 1] : null;
                if (day == null || day.Day != (int)(now / 1440) || Math.Abs(day.Index - b.Index) > 1e-12 || b.Series.Count > b.Board.SeriesDays) l.SeriesFaults++;
                for (int i = 1; i < b.Series.Count; i++)
                {
                    if (b.Series[i].Day != b.Series[i - 1].Day + 1) l.SeriesFaults++;
                }

                l.Days.Add(((int)(now / 1440), b.Index, b.Weakest().Score, b.Dependence));
            }

            if (tabs && minute % 360 == 30)
            {
                ulong hash = g.ComputeStateHash();
                l.Tab.Refresh(g);
                l.Refreshes++;
                if (hash != g.ComputeStateHash()) l.ReadOnlyBreaks++;
                if (l.Tab.Visible && (l.Tab.Areas.Count != b.Areas.Count || l.Tab.Changes.Count != b.Changes.Count || l.Tab.CanFollow != (b.Open && b.RecommendationKind != BoardRecommendationKind.None)))
                {
                    l.PanelFaults++;
                }
            }
        }

        /// <summary>Un cambio anotado en <paramref name="now"/> por cada indicador que los efectos mueven por encima del umbral.</summary>
        private static void CheckChange(DoctrineBoardState b, BoardLedger l, IReadOnlyList<StatModifier> effects, int rank, long now, string cause)
        {
            for (int i = 0; i < effects.Count; i++)
            {
                BoardIndicator ind = b.FindIndicator(effects[i].Stat);
                if (ind == null) continue;
                double g = Math.Abs(DoctrineBoardState.EffectGain(ind.Definition, effects[i].Scaled(rank)));
                if (g < b.Board.ChangeShare * ind.Definition.Target * 1.5) continue;
                l.ChangeChecks++;
                // La orden del cuadro corta en el minuto en que se ejecuta, al principio del paso; el sistema, al cierre del ciclo.
                if (!b.Changes.Any(ch => (ch.Minute == now || ch.Minute == now - 1) && ch.Indicator == ind.Id && ch.Text.Contains(cause + " +"))) l.ChangeFaults++;            }
        }

        /// <summary>El corte de la hora contra el registro de modificadores.</summary>
        private static void CheckCut(GameManager g, DoctrineBoardState b, BoardLedger l)
        {
            l.Cuts++;
            ModifierRegistry reg = g.Context.Modifiers;
            if (b.SourceTotal != reg.SourceCount || b.Origins.Sum(o => o.Sources) != b.SourceTotal) l.SourceFaults++;
            string[] permanent = b.Origins.Where(o => o.Tier == BoardTier.Permanent).Select(o => o.Definition.Prefix).ToArray();
            string[] sources = reg.Sources.OrderBy(x => x, StringComparer.Ordinal).ToArray();
            foreach (BoardIndicator ind in b.Indicators)
            {
                DoctrineBoardDefinition d = ind.Definition;
                bool higher = d.Better == BoardBetter.Higher;
                double total = d.Scale == BoardScale.Additive ? (higher ? 1 : -1) * reg.AdditiveOf(d.Stat) : (higher ? reg.Factor(d.Stat) - 1 : 1 - reg.Factor(d.Stat));
                if (Math.Abs(total - ind.Total) > 1e-12) l.CutFaults++;
                double perm = 0;
                foreach (string prefix in permanent)
                {
                    double add = 0, pct = 0, mul = 1;
                    foreach (string src in sources)
                    {
                        if (!src.StartsWith(prefix, StringComparison.Ordinal)) continue;
                        foreach (StatModifier m in reg.GetSource(src))
                        {
                            if (m.Stat != d.Stat) continue;
                            if (m.Kind == ModifierKind.Add) add += m.Value;
                            else if (m.Kind == ModifierKind.Percent) pct += m.Value;
                            else mul *= m.Value;
                        }
                    }

                    perm += d.Scale == BoardScale.Additive ? (higher ? add : -add) : higher ? (1 + pct) * mul - 1 : 1 - (1 + pct) * mul;
                }

                if (Math.Abs(perm - ind.Permanent) > 1e-9) l.PermanentFaults++;
            }
        }

        /// <summary>
        /// CUADRO: atiende la recomendación del cuadro, tras comprobar que no hay un área más débil con medida al alcance.
        /// CATÁLOGO: con la mesa libre redacta el suspendido o el primero con pruebas por orden del catálogo; si no, adopta la
        /// primera norma pagable por orden del catálogo.
        /// </summary>
        private static void BoardPolicy(GameManager g, DoctrineState s, DoctrineBoardState b, DoctrineTreeState t, BoardLedger l)
        {
            if (l.Follow)
            {
                if (b.RecommendationKind == BoardRecommendationKind.None) return;
                double recScore = b.Areas[b.RecommendationArea].Score;
                for (int a = 0; a < b.Areas.Count; a++)
                {
                    if (b.Areas[a].Score >= recScore - 1e-9) continue;
                    if (BestGain(b, s, t, a) > 1e-6) l.WeakestFaults++;
                }

                l.Pending = new FollowBoardRecommendationCommand(b.RecommendationId);
                g.Enqueue(l.Pending);
                return;
            }

            if (s.Drafting == null)
            {
                DoctrineDocument next = s.Documents.FirstOrDefault(d => s.StatusOf(d) == DoctrineStatus.Suspended)
                                        ?? s.Documents.FirstOrDefault(d => s.StatusOf(d) == DoctrineStatus.Available);
                if (next != null)
                {
                    g.Enqueue(new DraftDoctrineCommand(next.Id));
                    l.CatalogDrafts++;
                    l.Actions.Add("DOC " + next.Id.Substring(4));
                    return;
                }
            }

            foreach (DoctrineTreeNode n in t.Nodes)
            {
                string detail;
                if (t.CanAdopt(n, out detail) != DoctrineTreeResult.Ok) continue;
                g.Enqueue(new AdoptDoctrineNodeCommand(n.Id));
                l.CatalogAdoptions++;
                l.Actions.Add("ARB " + n.Id.Substring(4));
                return;
            }
        }

        /// <summary>La mejor subida del índice del área <paramref name="area"/> entre las medidas al alcance.</summary>
        private static double BestGain(DoctrineBoardState b, DoctrineState s, DoctrineTreeState t, int area)
        {
            double best = 0, all;
            if (s.Drafting == null)
            {
                foreach (DoctrineDocument d in s.Documents)
                {
                    DoctrineStatus st = s.StatusOf(d);
                    if (st == DoctrineStatus.Available || st == DoctrineStatus.Suspended) best = Math.Max(best, b.Evaluate(d.Definition.Effects, area, out all));
                }
            }

            foreach (DoctrineTreeNode n in t.Nodes)
            {
                string detail;
                if (t.CanAdopt(n, out detail) == DoctrineTreeResult.Ok) best = Math.Max(best, b.Evaluate(n.Definition.Effects, area, out all));
            }

            return best;
        }
    }
}
