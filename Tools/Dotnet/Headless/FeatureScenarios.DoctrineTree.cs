using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
using Retaguardia.Economy;
using Retaguardia.Economy.Personnel;
using Retaguardia.Presentation;
using Retaguardia.Progression.Doctrine;
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int TreeDays = 7;
        private const int TreeTwinSave = 3 * 1440 + 320;

        /// <summary>Plan de inversión del mando: el siguiente rango se adopta en cuanto el archivo lo cubre.</summary>
        private static readonly string[] TreePlan =
        {
            "tre.cmd.staff", "tre.ind.stock", "tre.ind.presses", "tre.fre.watch", "tre.cmd.drafting", "tre.log.fuel", "tre.log.stores",
            "tre.ind.stock", "tre.cmd.criterion", "tre.fre.watch", "tre.cmd.staff", "tre.ind.lines", "tre.fre.marksmanship", "tre.log.convoy",
        };

        /// <summary>Lo que se mide de una campaña del escenario del árbol.</summary>
        private sealed class TreeLedger
        {
            public readonly DoctrineLedger Doc = new DoctrineLedger();
            public readonly DoctrineTreeModel Tab = new DoctrineTreeModel();
            public bool Invest;
            public int Step;
            public readonly List<string> Adopted = new List<string>();
            public int AdoptFaults, ArchiveFaults, SourceFaults, Refreshes, ReadOnlyBreaks;
            public bool PendingArchive;
            public long FirstMinute = -1, PressAt = -1, SessionAt = -1;
            public double ScrapFirst = -1, HeldFirst = -1;
            public int OfficersFirst = -1, CountedFirst = -1, SessionLog = -1, StartLog = -1, LateSessions;
            public bool StartOk;
            public long SessionSeq = -1;
        }

        /// <summary>
        /// 0.0.62: árbol permanente de doctrina. Tres campañas encadenadas de 7 días con la conducción del escenario de
        /// doctrina, en las que el mando adopta los rangos de su plan en cuanto el archivo los cubre (a la media hora, para
        /// medir limpio cada hora en punto). Una línea SIN ÁRBOL con la misma semilla redacta igual pero no invierte nada.
        /// Comprueba la sesión de la Junta, el gasto exacto del archivo por rango y su efecto sobre la bonificación del Alto
        /// Mando, los efectos por rango como fuentes tre:&lt;id&gt;, el acopio y las autorizaciones en el acto y al abrir cada
        /// campaña (una sola vez), el legado del repliegue con la campaña de cada rango, una gemela de la campaña 2 guardada
        /// y cargada el día 3, la pestaña DOCTRINA y el coste.
        /// </summary>
        private static void DoctrineTree(Report report, ulong seed)
        {
            GameManager a1 = Program.CreateGame(seed);
            a1.Start();
            GameManager n1 = Program.CreateGame(seed);
            n1.Start();
            int tps = a1.Config.TicksPerSecond;
            var t1 = new TreeLedger { Invest = true };
            var tn1 = new TreeLedger();
            for (int minute = 1; minute <= TreeDays * 1440; minute++)
            {
                TreeMinute(a1, minute, t1, tps, false);
                TreeMinute(n1, minute, tn1, tps, false);
            }

            DoctrineTreeState s1 = a1.Context.Services.Get<DoctrineTreeState>(), sn1 = n1.Context.Services.Get<DoctrineTreeState>();
            Dictionary<string, int> ranks1 = s1.Nodes.Where(n => n.Rank > 0).ToDictionary(n => n.Id, n => n.Rank);
            int spent1 = s1.CampaignSpent;
            double held1 = DocHeld(a1), heldN1 = DocHeld(n1);
            int e1 = a1.Context.Services.Get<PrestigeState>().Earned, en1 = n1.Context.Services.Get<PrestigeState>().Earned;
            bool spentOk1 = spent1 == s1.Nodes.Sum(n => n.Spent) && Math.Abs(a1.Context.Counters.Get(DoctrineTreeSystem.SpentCounter) - spent1) < 1e-9
                            && sn1.RanksAdopted() == 0 && sn1.CampaignSpent == 0;
            RegroupOutcome o1 = PrsRegroup(a1);
            RegroupOutcome on1 = PrsRegroup(n1);
            a1.Dispose();
            n1.Dispose();
            if (!o1.Executed || !on1.Executed)
            {
                report.Check("ÁRBOL: repliegue de la campaña 1 ejecutado", false);
                o1.Game?.Dispose();
                on1.Game?.Dispose();
                return;
            }

            // Campaña 2 con el árbol frente a la línea sin árbol; gemela archivada tras el repliegue.
            GameManager a2 = o1.Game, n2 = on1.Game;
            DoctrineTreeState s2 = a2.Context.Services.Get<DoctrineTreeState>(), sn2 = n2.Context.Services.Get<DoctrineTreeState>();
            bool legacy2 = s2.Nodes.Where(n => n.Rank > 0).ToDictionary(n => n.Id, n => n.Rank).OrderBy(k => k.Key, StringComparer.Ordinal)
                               .SequenceEqual(ranks1.OrderBy(k => k.Key, StringComparer.Ordinal))
                           && s2.InheritedRanks == ranks1.Values.Sum() && s2.PastSpent == spent1 && s2.CampaignSpent == 0 && !s2.Started
                           && s2.Nodes.Where(n => n.Rank > 0).All(n => n.AdoptedCampaign == 1 && n.InheritedRank == n.Rank)
                           && TreeSources(a2, s2) && sn2.RanksAdopted() == 0
                           && Math.Abs(DocHeld(a2) - (held1 + e1)) < 1e-9 && Math.Abs(DocHeld(n2) - (heldN1 + en1)) < 1e-9;
            var saves0 = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            saves0.Save(a2, SaveReason.Regroup);
            LoadOutcome load0 = saves0.Load(cfg => Program.CreateGameUnstarted(cfg), a2.Config);
            GameManager w2 = load0.Game;
            bool twinStart = load0.Status == LoadStatus.Loaded && load0.Warnings.Count == 0 && w2 != null && w2.ComputeStateHash() == a2.ComputeStateHash();
            var t2 = new TreeLedger { Invest = true };
            var tw2 = new TreeLedger { Invest = true };
            var tn2 = new TreeLedger();
            bool twinMid = false;
            string twinState = string.Empty;
            for (int minute = 1; minute <= TreeDays * 1440; minute++)
            {
                TreeMinute(a2, minute, t2, tps, true);
                TreeMinute(n2, minute, tn2, tps, false);
                if (w2 != null) TreeMinute(w2, minute, tw2, tps, false);
                if (minute != TreeTwinSave || w2 == null) continue;
                var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                saves.Save(w2, SaveReason.Manual);
                LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), w2.Config);
                DoctrineTreeState lt = load.Game != null ? load.Game.Context.Services.Get<DoctrineTreeState>() : null;
                twinMid = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0 && lt != null && lt.Started && lt.RanksAdopted() == s2.RanksAdopted()
                          && lt.Delivered == s2.Delivered && load.Game.ComputeStateHash() == a2.ComputeStateHash();
                twinState = lt != null ? lt.RanksAdopted() + " RANGOS · " + lt.CampaignSpent + " EXD INVERTIDOS EN LA CAMPAÑA" : "CARGA " + load.Status;
                w2.Dispose();
                w2 = load.Game;
            }

            bool twinEnd = w2 != null && w2.ComputeStateHash() == a2.ComputeStateHash();
            w2?.Dispose();
            Dictionary<string, int> ranks2 = s2.Nodes.Where(n => n.Rank > 0).ToDictionary(n => n.Id, n => n.Rank);
            string[] adopted2 = s2.Nodes.Where(n => n.Rank > n.InheritedRank).Select(n => n.Id).ToArray();
            int spent2 = s2.CampaignSpent;
            bool edge = t2.OfficersFirst > tn2.OfficersFirst && t2.ScrapFirst > tn2.ScrapFirst && t2.PressAt >= 0 && (tn2.PressAt < 0 || t2.PressAt <= tn2.PressAt)
                        && t2.SessionAt >= 0 && t2.SessionAt - t2.FirstMinute <= 1 && t2.CountedFirst < tn2.CountedFirst;
            RegroupOutcome o2 = PrsRegroup(a2);
            GameManager a3 = o2.Game;
            DoctrineTreeState s3 = a3 != null ? a3.Context.Services.Get<DoctrineTreeState>() : null;
            bool legacy3 = s3 != null && s3.Nodes.Where(n => n.Rank > 0).ToDictionary(n => n.Id, n => n.Rank).OrderBy(k => k.Key, StringComparer.Ordinal)
                               .SequenceEqual(ranks2.OrderBy(k => k.Key, StringComparer.Ordinal))
                           && s3.PastSpent == spent1 + spent2 && s3.InheritedRanks == ranks2.Values.Sum()
                           && ranks1.Keys.All(id => s3.Find(id).AdoptedCampaign == 1)
                           && adopted2.All(id => s3.Find(id).LastCampaign == 2 && (ranks1.ContainsKey(id) || s3.Find(id).AdoptedCampaign == 2));

            // Campaña 3: primer minuto (acopio, autorizaciones, pestaña) y archivo tras el repliegue.
            bool start3 = false, archived = false;
            if (a3 != null)
            {
                UnlockState u3 = a3.Context.Services.Get<UnlockState>();
                a3.Step(60L * tps);
                start3 = s3.Started && u3.IsUnlocked(DoctrineState.UnlockId) && a3.Context.Services.Get<DoctrineState>().Constituted
                         && s3.Nodes.Where(n => n.Rank > 0).SelectMany(n => n.Definition.Unlocks).All(u3.IsUnlocked)
                         && CountLog(a3, "NORMAS PERMANENTES DE DOCTRINA EN VIGOR DESDE EL PRIMER MINUTO DE LA CAMPAÑA 3") == 1
                         && (s3.Delivered.Length > 0) == s3.Nodes.Any(n => n.Rank > 0 && n.Definition.Stock.Count > 0);
                var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                bool saved = saves.Save(a3, SaveReason.Regroup);
                LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), new GameConfig());
                DoctrineTreeState b = load.Game != null ? load.Game.Context.Services.Get<DoctrineTreeState>() : null;
                archived = saved && load.Status == LoadStatus.Loaded && load.Warnings.Count == 0 && b != null && b.RanksAdopted() == s3.RanksAdopted()
                           && b.PastSpent == s3.PastSpent && b.Started && load.Game.ComputeStateHash() == a3.ComputeStateHash();
                load.Game?.Dispose();
            }

            Line("CAMPAÑA 1: JUNTA EN SESIÓN " + When(t1.SessionAt) + " · ADOPTADOS " + t1.Adopted.Count + " RANGOS (" + string.Join(", ", t1.Adopted) + ") · " + spent1
                 + " EXD INVERTIDOS · QUEDAN " + DoctrineTreeState.Number(held1) + " EXD (SIN ÁRBOL " + DoctrineTreeState.Number(heldN1) + ")");
            Line("CAMPAÑA 2: " + s2.InheritedRanks + " RANGOS HEREDADOS EN VIGOR ANTES DEL PRIMER CICLO · ACOPIO AL ABRIR: " + (s2.Delivered.Length > 0 ? s2.Delivered : "NINGUNO")
                 + " · OFICIALES " + t2.OfficersFirst + " (SIN ÁRBOL " + tn2.OfficersFirst + ") · CHATARRA EN EL MIN 1 " + DoctrineTreeState.Number(t2.ScrapFirst) + " (SIN ÁRBOL "
                 + DoctrineTreeState.Number(tn2.ScrapFirst) + ")");
            Line("   PRENSA DE CALIBRE DE FUSIL AUTORIZADA " + When(t2.PressAt) + " (SIN ÁRBOL " + When(tn2.PressAt) + ") · BONIFICACIÓN DEL ARCHIVO AL ABRIR: CUENTAN " + t2.CountedFirst
                 + " EXD (SIN ÁRBOL " + tn2.CountedFirst + ") · ADOPTADOS EN LA CAMPAÑA: " + (t2.Adopted.Count > 0 ? string.Join(", ", t2.Adopted) : "NINGUNO") + " · " + spent2 + " EXD");
            Line("CAMPAÑA 3: " + (s3 != null ? s3.RanksAdopted() + " DE " + s3.RanksTotal() + " RANGOS EN " + s3.NodesAdopted() + " NORMAS · " + s3.TotalSpent + " EXD INVERTIDOS EN TOTAL · ARCHIVADA Y CARGADA "
                                              + (archived ? "CONFORME" : "CON DIFERENCIAS") : "NO ABIERTA"));
            Line("   EN VIGOR: " + (s3 != null ? s3.InForce() : "—"));
            Line("PESTAÑA DOCTRINA (CAMPAÑA 2): " + t2.Tab.BoardText + " · " + t2.Tab.SummaryText);
            Line("   " + t2.Tab.CampaignText + " · " + t2.Tab.Totals);
            Line("GEMELA DE LA CAMPAÑA 2 ARCHIVADA TRAS EL REPLIEGUE Y GUARDADA DE NUEVO EN EL MIN " + TreeTwinSave + ": " + twinState);

            report.Check("SESIÓN: la Junta da parte una sola vez por campaña en cuanto admite órdenes: tras dos jornadas en la campaña 1 y desde el primer minuto con normas heredadas",
                t1.SessionLog == 1 && t2.SessionLog == 1 && t1.LateSessions == 0 && t2.LateSessions == 0 && t1.SessionAt >= 2880 && t1.SessionAt <= 2882 && t2.SessionAt >= 0 && t2.SessionAt - t2.FirstMinute <= 1);
            report.Check("ADOPCIÓN: cada rango sube uno, descuenta del archivo exactamente su coste, suma al contador y concede sus autorizaciones en el acto; la línea sin árbol no invierte",
                t1.AdoptFaults == 0 && t2.AdoptFaults == 0 && t1.Adopted.Count >= 2 && t2.Adopted.Count >= 1 && spentOk1 && tn1.Adopted.Count == 0 && tn2.Adopted.Count == 0);
            report.Check("ARCHIVO: lo invertido deja de contar para la bonificación del Alto Mando al minuto siguiente",
                t1.ArchiveFaults == 0 && t2.ArchiveFaults == 0);
            report.Check("EFECTOS: cada hora en punto rige una fuente tre:<id> por norma con efectos adoptada, escalada a su rango, y ninguna sin adoptar",
                t1.SourceFaults == 0 && t2.SourceFaults == 0 && tn1.SourceFaults == 0 && tn2.SourceFaults == 0);
            report.Check("LEGADO 1: la campaña 2 abre con los rangos de la 1, su campaña de adopción y sus efectos en vigor antes del primer ciclo; el archivo viaja sin lo invertido",
                legacy2);
            report.Check("APERTURA: al primer minuto de la campaña 2 se entrega el acopio una sola vez, la pestaña y la oficina quedan constituidas y la Junta da parte de lo que rige",
                t2.StartOk && t2.StartLog == 1 && t1.StartLog == 0 && s2.Delivered.Length > 0);
            report.Check("VENTAJA Y COSTE: con el árbol la campaña 2 abre con más oficiales, más chatarra y la prensa de fusil antes; sin árbol conserva más expedientes que cuentan para la bonificación",
                edge);
            report.Check("LEGADO 2: la campaña 3 recibe los rangos de las campañas 1 y 2 con su campaña, abre con acopio, autorizaciones y pestaña, y se archiva y carga igual",
                o2.Executed && legacy3 && start3 && archived);
            report.Check("ÁRBOL: gemela de la campaña 2 archivada tras el repliegue y guardada de nuevo el día 3, idéntica hasta el final y sin repetir el acopio",
                twinStart && twinMid && twinEnd);
            report.Check("PESTAÑA DOCTRINA: junta, ramas y normas del árbol sin alterar la partida",
                t2.Refreshes > 0 && t2.ReadOnlyBreaks == 0 && t2.Tab.Visible && t2.Tab.Open && t2.Tab.Branches.Count == 4 && t2.Tab.Branches.Sum(b => b.Nodes.Count) == 14
                && t2.Tab.InForce.Count == s2.NodesAdopted());

            // Coste: la campaña 3 seis horas, tras calentar.
            if (a3 != null)
            {
                var t3 = new TreeLedger { Invest = true };
                for (int minute = 61; minute <= 360; minute++) TreeMinute(a3, minute, t3, tps, false);
                long measured = 6L * 60 * tps;
                long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
                var watch = System.Diagnostics.Stopwatch.StartNew();
                a3.Step(measured);
                watch.Stop();
                double us = watch.Elapsed.TotalMilliseconds * 1000.0 / measured, perCycle = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
                var model = new DoctrineTreeModel();
                var refresh = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 20; i++) model.Refresh(a3);
                refresh.Stop();
                double ms = refresh.Elapsed.TotalMilliseconds / 20;
                Line("COSTE CON EL ÁRBOL DE DOCTRINA: " + us.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + perCycle.ToString("0.0", CultureInfo.InvariantCulture)
                     + " B/CICLO · REFRESCO DEL ÁRBOL " + ms.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
                report.Check("ÁRBOL: coste estable (< 45 µs y < 128 B por ciclo; árbol < 10 ms)", us < 45 && perCycle < 128 && ms < 10);
                a3.Dispose();
            }

            a2.Dispose();
            n2.Dispose();
        }

        private static string When(long minute) => minute >= 0 ? RearPersonnelState.When(minute) : "SIN AUTORIZAR";

        /// <summary>Un minuto: la política de inversión a la media hora, la conducción de doctrina y las medidas del árbol.</summary>
        private static void TreeMinute(GameManager g, int minute, TreeLedger t, int tps, bool tabs)
        {
            DoctrineTreeState s = g.Context.Services.Get<DoctrineTreeState>();
            PrestigeState p = g.Context.Services.Get<PrestigeState>();
            UnlockState unlocks = g.Context.Services.Get<UnlockState>();
            string queued = null;
            int cost = 0, rank0 = 0;
            double held0 = 0, spent0 = 0;
            if (t.Invest && minute % 60 == 30 && s.Open)
            {
                while (t.Step < TreePlan.Length && s.Find(TreePlan[t.Step]).Maxed) t.Step++;
                if (t.Step < TreePlan.Length)
                {
                    DoctrineTreeNode n = s.Find(TreePlan[t.Step]);
                    if (s.StatusOf(n) == DoctrineTreeStatus.Available)
                    {
                        queued = n.Id;
                        cost = n.NextCost;
                        rank0 = n.Rank;
                        held0 = DocHeld(g);
                        spent0 = g.Context.Counters.Get(DoctrineTreeSystem.SpentCounter);
                        g.Enqueue(new AdoptDoctrineNodeCommand(n.Id));
                        t.Step++;
                    }
                }
            }

            DocMinute(g, minute, t.Doc, tps, tabs);
            long now = s.Now;
            if (t.FirstMinute < 0)
            {
                t.FirstMinute = now;
                EconomyState eco = g.Context.Services.Get<EconomyState>();
                t.ScrapFirst = eco.Base.Get(eco.Catalog.Require("res.scrap"));
                t.HeldFirst = DocHeld(g);
                t.OfficersFirst = g.Context.Services.Get<DoctrineState>().Officers;
                t.CountedFirst = p.Counted;
                bool inherited = s.RanksAdopted() > 0;
                t.StartLog = CountLog(g, "NORMAS PERMANENTES DE DOCTRINA EN VIGOR DESDE EL PRIMER MINUTO");
                t.StartOk = s.Started && (!inherited || (unlocks.IsUnlocked(DoctrineState.UnlockId) && g.Context.Services.Get<DoctrineState>().Constituted
                                                         && s.Nodes.Where(n => n.Rank > 0).SelectMany(n => n.Definition.Unlocks).All(unlocks.IsUnlocked)));
            }

            if (t.SessionAt < 0 && s.Announced)
            {
                t.SessionAt = now;
                t.SessionLog = CountLog(g, "JUNTA DE DOCTRINA EN SESIÓN");
                t.SessionSeq = g.Log.FindLatestContaining("JUNTA DE DOCTRINA EN SESIÓN").Sequence;
            }
            else if (t.SessionAt >= 0 && minute % 60 == 0)
            {
                Core.Logging.LogEntry e = g.Log.FindLatestContaining("JUNTA DE DOCTRINA EN SESIÓN");
                if (e.IsValid && e.Sequence != t.SessionSeq) t.LateSessions++;
            }
            if (t.PressAt < 0 && unlocks.IsUnlocked("unl.press.rifle")) t.PressAt = now;
            if (queued != null)
            {
                DoctrineTreeNode n = s.Find(queued);
                bool ok = n.Rank == rank0 + 1 && Math.Abs(DocHeld(g) - (held0 - cost)) < 1e-9
                          && Math.Abs(g.Context.Counters.Get(DoctrineTreeSystem.SpentCounter) - spent0 - cost) < 1e-9
                          && n.Definition.Unlocks.All(unlocks.IsUnlocked) && n.LastCampaign == s.Campaign;
                if (ok) t.Adopted.Add(n.Title + " " + cost);
                else t.AdoptFaults++;
                t.PendingArchive = true;
            }
            else if (t.PendingArchive)
            {
                t.PendingArchive = false;
                if (p.Applied != p.Counted) t.ArchiveFaults++;
            }

            if (now % 60 == 0 && !TreeSources(g, s)) t.SourceFaults++;
            if (tabs && minute % 60 == 45)
            {
                ulong hash = g.ComputeStateHash();
                t.Tab.Refresh(g);
                t.Refreshes++;
                if (hash != g.ComputeStateHash()) t.ReadOnlyBreaks++;
            }
        }

        /// <summary>Una fuente tre:&lt;id&gt; por norma con efectos adoptada, con sus modificadores escalados al rango; ninguna más.</summary>
        private static bool TreeSources(GameManager g, DoctrineTreeState s)
        {
            int expected = 0;
            foreach (DoctrineTreeNode n in s.Nodes)
            {
                string key = DoctrineTreeState.Source(n.Id);
                bool want = n.Rank > 0 && n.Definition.Effects.Count > 0;
                if (g.Context.Modifiers.HasSource(key) != want) return false;
                if (!want) continue;
                expected++;
                IReadOnlyList<StatModifier> mods = g.Context.Modifiers.GetSource(key);
                if (mods.Count != n.Definition.Effects.Count) return false;
                for (int i = 0; i < mods.Count; i++)
                {
                    StatModifier m = n.Definition.Effects[i].Scaled(n.Rank);
                    if (mods[i].Stat != m.Stat || mods[i].Kind != m.Kind || Math.Abs(mods[i].Value - m.Value) > 1e-12) return false;
                }
            }

            return g.Context.Modifiers.Sources.Count(k => k.StartsWith(DoctrineTreeState.SourcePrefix, StringComparison.Ordinal)) == expected;
        }
    }
}
