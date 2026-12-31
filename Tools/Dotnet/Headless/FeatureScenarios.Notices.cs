using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat.Honours;
using Retaguardia.Core;
using Retaguardia.Core.Events;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;
using Retaguardia.Presentation;
using Retaguardia.Progression.Contracts;
using Retaguardia.Progression.Incidents;
using Retaguardia.Progression.Research;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int NtDays = 3;
        private const int NtReloadMinute = 2 * 1440 + 600;
        private const int NtReadEvery = 240;

        /// <summary>
        /// 0.0.77: la bandeja de avisos sigue una campaña real de tres jornadas con incidentes tácticos, operada por la red
        /// de industria. Cada minuto se cotejan sus avisos EN CURSO con el estado de la partida leído a mano (incidentes
        /// abiertos, pliegos, plazos de contrato, propuestas de condecoración, almacenes en su tope, obras asequibles y la
        /// Sección Técnica ociosa) y sus novedades con búferes propios del bus de eventos. Se comprueba que el tope de
        /// avisos se respeta, que al recargar la partida vuelven las mismas condiciones, que la bandeja no toca la
        /// simulación (gemela sin bandeja) y su coste.
        /// </summary>
        private static void Notices(Report report, ulong seed)
        {
            GameManager game = Program.CreateGameUnstarted(new GameConfig { Seed = seed });
            GameManager twin = Program.CreateGameUnstarted(new GameConfig { Seed = seed });
            game.Start();
            twin.Start();
            game.Context.Services.TryGet(out GameCatalog catalog);
            NoticeCatalog kinds = catalog != null && catalog.HasNotices ? catalog.Notices : NoticeCatalog.Empty;

            // Catálogo: una clase por fuente, cada pestaña existe y las de estado no se agrupan.
            int faults = 0;
            foreach (string source in NoticeSources.All)
            {
                if (kinds.OfSource(source) == null) faults++;
            }

            foreach (NoticeDefinition d in kinds.Kinds)
            {
                if (InstructionModel.TabOf(d.Tab) == null) faults++;
                if (NoticeSources.IsHeld(d.Source) && d.Coalesce != 0) faults++;
            }

            Line(string.Format(CultureInfo.InvariantCulture, "BANDEJA: {0} CLASES ({1} DE ESTADO, {2} DE NOVEDAD; {3} INMEDIATAS, {4} PRIORITARIAS) · {5} FALLOS DE CATÁLOGO",
                kinds.Count, kinds.Kinds.Count(k => NoticeSources.IsHeld(k.Source)), kinds.Kinds.Count(k => !NoticeSources.IsHeld(k.Source)),
                kinds.Kinds.Count(k => k.Level == NoticeLevel.Immediate), kinds.Kinds.Count(k => k.Level == NoticeLevel.Priority), faults));
            report.Check("BANDEJA: notices.json da una clase por cada una de las 11 fuentes, con pestaña existente y sin agrupar los avisos de estado",
                kinds.Count == NoticeSources.All.Length && faults == 0);

            var tray = new NoticeTrayModel();
            tray.Refresh(game);
            EventBuffer<UnlockGranted> unlocks = game.Context.Events.CreateBuffer<UnlockGranted>(512);
            EventBuffer<UpgradeCompleted> works = game.Context.Events.CreateBuffer<UpgradeCompleted>(512);
            EventBuffer<ResourceWasted> waste = game.Context.Events.CreateBuffer<ResourceWasted>(1024);
            game.Context.Services.TryGet(out ResearchState research);
            int closedAtBind = research != null && research.Configured ? research.Files.Count(f => f.Closed) : 0;

            var og = new IndustryOperator(IndustryOperator.PlanUpTo(15)) { MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true };
            var ot = new IndustryOperator(IndustryOperator.PlanUpTo(15)) { MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true };
            int tps = game.Config.TicksPerSecond;
            var mismatches = new Dictionary<string, int>(StringComparer.Ordinal);
            var heldMinutes = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (string s in NoticeSources.All)
            {
                mismatches[s] = 0;
                heldMinutes[s] = 0;
            }

            int unlockEvents = 0, workEvents = 0, wasteEvents = 0, maxRows = 0, maxHeld = 0, archived = 0, read = 0;
            double wasteAmount = 0;
            string firstMismatch = null;
            int reloadHeld = -1, reloadSame = -1, reloadWarnings = -1;
            var scanWatch = new Stopwatch();
            long scanMinutes = 0, quietBytes = 0, quietScans = 0;
            for (int minute = 1; minute <= NtDays * 1440; minute++)
            {
                og.Decide(game);
                ot.Decide(twin);
                game.Step(tps);
                twin.Step(tps);
                while (unlocks.TryDequeue(out UnlockGranted _)) unlockEvents++;
                while (works.TryDequeue(out UpgradeCompleted _)) workEvents++;
                while (waste.TryDequeue(out ResourceWasted w))
                {
                    if (!(w.Amount > 1e-9)) continue;
                    wasteEvents++;
                    wasteAmount += w.Amount;
                }

                int revision = tray.Revision;
                long a0 = GC.GetAllocatedBytesForCurrentThread();
                scanWatch.Start();
                tray.Refresh(game);
                scanWatch.Stop();
                long bytes = GC.GetAllocatedBytesForCurrentThread() - a0;
                scanMinutes++;
                if (tray.Revision == revision)
                {
                    quietBytes += bytes;
                    quietScans++;
                }

                foreach (KeyValuePair<string, HashSet<string>> truth in NtTruth(game, kinds))
                {
                    HashSet<string> held = NtHeld(tray, truth.Key);
                    heldMinutes[truth.Key] += held.Count;
                    if (held.SetEquals(truth.Value)) continue;
                    mismatches[truth.Key]++;
                    firstMismatch ??= string.Format(CultureInfo.InvariantCulture, "{0} EN {1}: BANDEJA [{2}] · PARTIDA [{3}]", truth.Key,
                        NoticeTrayModel.When(tray.Now), string.Join(",", held), string.Join(",", truth.Value));
                }

                maxRows = Math.Max(maxRows, tray.All.Count);
                maxHeld = Math.Max(maxHeld, tray.HeldCount);

                // El mando lee la bandeja cada cuatro horas: lo más urgente primero, luego todo, y archiva lo leído.
                if (minute % NtReadEvery == 0)
                {
                    NoticeRow urgent = tray.All.Where(r => !r.Read).OrderByDescending(r => (int)r.Level).ThenByDescending(r => r.Updated).FirstOrDefault();
                    if (urgent != null && tray.View(urgent).HasValue) read++;
                    read += tray.MarkAllRead();
                    archived += tray.ArchiveRead();
                }

                if (minute == NtReloadMinute)
                {
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(game, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), game.Config);
                    reloadWarnings = load.Status == LoadStatus.Loaded ? load.Warnings.Count : -1;
                    if (load.Game != null)
                    {
                        var again = new NoticeTrayModel();
                        again.Refresh(load.Game);
                        reloadHeld = tray.HeldCount;
                        reloadSame = NoticeSources.All.Where(NoticeSources.IsHeld).Count(s => NtHeld(tray, s).SetEquals(NtHeld(again, s)));
                        load.Game.Dispose();
                    }
                }
            }

            int closedNow = research != null && research.Configured ? research.Files.Count(f => f.Closed) : 0;
            int totalMismatch = mismatches.Values.Sum();
            Line("  FUENTE              MIN·AVISO  DESAJUSTES  NOVEDADES");
            foreach (NoticeDefinition k in kinds.Kinds)
            {
                Line(string.Format(CultureInfo.InvariantCulture, "  {0,-18} {1,10} {2,11} {3,10}", k.Source, heldMinutes[k.Source], mismatches[k.Source],
                    NoticeSources.IsHeld(k.Source) ? "—" : tray.Novelties(k).ToString(CultureInfo.InvariantCulture)));
            }

            Line(string.Format(CultureInfo.InvariantCulture, "CAMPAÑA: {0} JORNADAS · {1} AVISOS LEVANTADOS · {2} AGRUPADOS · {3} RESUELTOS · {4} REABIERTOS · {5} RETIRADOS · MÁX. {6} EN BANDEJA, {7} EN CURSO",
                NtDays, tray.Raised, tray.Coalesced, tray.Resolved, tray.Reopened, tray.Dropped, maxRows, maxHeld));
            if (firstMismatch != null) Line("PRIMER DESAJUSTE: " + firstMismatch);
            report.Check("SONDAS: cada minuto los avisos EN CURSO son exactamente los incidentes, pliegos, plazos, propuestas, almacenes llenos, obras asequibles y la sección ociosa de la partida",
                totalMismatch == 0);

            report.Check("SONDAS: la campaña levanta y resuelve avisos de estado (incidentes y obras asequibles entre ellos)",
                heldMinutes[NoticeSources.IncidentOpen] > 0 && heldMinutes[NoticeSources.UpgradeReady] > 0 && tray.Resolved > 0);

            NoticeDefinition unlockKind = kinds.OfSource(NoticeSources.Unlock);
            NoticeDefinition doneKind = kinds.OfSource(NoticeSources.UpgradeDone);
            NoticeDefinition wasteKind = kinds.OfSource(NoticeSources.Waste);
            NoticeDefinition closedKind = kinds.OfSource(NoticeSources.ResearchClosed);
            Line(string.Format(CultureInfo.InvariantCulture,
                "NOVEDADES: AUTORIZACIONES {0}/{1} · OBRAS TERMINADAS {2}/{3} · PÉRDIDAS {4}/{5} ({6:0.##}/{7:0.##}) · EXPEDIENTES {8}/{9}",
                tray.Novelties(unlockKind), unlockEvents, tray.Novelties(doneKind), workEvents, tray.Novelties(wasteKind), wasteEvents,
                tray.Accumulated(wasteKind), wasteAmount, tray.Novelties(closedKind), closedNow - closedAtBind));
            report.Check("NOVEDADES: autorizaciones, obras terminadas, pérdidas (y su cantidad) y expedientes cerrados cuadran uno a uno con el bus de eventos y la Sección Técnica",
                tray.Novelties(unlockKind) == unlockEvents && tray.Novelties(doneKind) == workEvents && tray.Novelties(wasteKind) == wasteEvents
                && Math.Abs(tray.Accumulated(wasteKind) - wasteAmount) < 1e-6 * Math.Max(1, wasteAmount)
                && tray.Novelties(closedKind) == closedNow - closedAtBind && unlockEvents > 0 && workEvents > 0);

            Line(string.Format(CultureInfo.InvariantCulture, "LECTURA: {0} AVISOS LEÍDOS · {1} ARCHIVADOS · {2} SIN LEER AL CIERRE · TOPE {3}",
                read, archived, tray.Unread, NoticeTrayModel.MaxRows));
            report.Check("LECTURA: la bandeja nunca pasa de su tope, el mando la lee y archiva, y lo archivado no vuelve",
                maxRows <= NoticeTrayModel.MaxRows && read > 0 && archived > 0 && tray.All.All(r => r.Held || !r.Read));

            int heldKinds = NoticeSources.All.Count(NoticeSources.IsHeld);
            Line(string.Format(CultureInfo.InvariantCulture, "RECARGA EN {0}: {1} AVISOS EN CURSO · {2}/{3} FUENTES DE ESTADO IGUALES · {4} AVISOS DE CARGA",
                NoticeTrayModel.When(NtReloadMinute + 360), reloadHeld, reloadSame, heldKinds, reloadWarnings));
            report.Check("RECARGA: la bandeja no se archiva; al recargar la partida vuelven exactamente las mismas condiciones en curso",
                reloadWarnings == 0 && reloadSame == heldKinds && reloadHeld > 0);

            bool sameHash = game.ComputeStateHash() == twin.ComputeStateHash();
            Line("GEMELA SIN BANDEJA: HUELLA " + (sameHash ? "IGUAL" : "DISTINTA"));
            report.Check("GEMELA: la bandeja solo lee; la partida con bandeja y su gemela sin ella terminan con la misma huella", sameHash);

            // Coste: lectura sin minuto nuevo (cada cuadro de la consola) y barrido de sondas por minuto de campaña.
            const int Rounds = 20000;
            for (int i = 0; i < 200; i++) tray.Refresh(game);
            var sw = new Stopwatch();
            long alloc0 = GC.GetAllocatedBytesForCurrentThread();
            sw.Start();
            for (int i = 0; i < Rounds; i++) tray.Refresh(game);
            sw.Stop();
            long idleBytes = GC.GetAllocatedBytesForCurrentThread() - alloc0;
            double idleUs = sw.Elapsed.TotalMilliseconds * 1000.0 / Rounds;
            double scanUs = scanWatch.Elapsed.TotalMilliseconds * 1000.0 / Math.Max(1, scanMinutes);
            Line(string.Format(CultureInfo.InvariantCulture, "COSTE: LECTURA SIN CAMBIOS {0:0.000} µs Y {1} B · BARRIDO POR MINUTO {2:0.0} µs · {3} BARRIDOS SIN CAMBIOS CON {4} B",
                idleUs, idleBytes, scanUs, quietScans, quietBytes));
            // Un barrido sin cambios puede rehacer cachés compartidas de la partida (la de modificadores, al cambiar una fuente):
            // se exige < 1 B de media por barrido, no cero absoluto.
            report.Check("COSTE: leer sin minuto nuevo < 1 µs y 0 B; barrer las sondas < 100 µs por minuto; los barridos sin cambios no asignan memoria propia (< 1 B por barrido)",
                idleUs < 1 && idleBytes == 0 && scanUs < 100 && quietScans > scanMinutes / 2 && quietBytes < quietScans);

            twin.Dispose();
            game.Dispose();
        }

        /// <summary>Condiciones en curso leídas a mano de la partida, por fuente de estado.</summary>
        private static Dictionary<string, HashSet<string>> NtTruth(GameManager game, NoticeCatalog kinds)
        {
            var truth = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            HashSet<string> Set(string source) => truth[source] = new HashSet<string>(StringComparer.Ordinal);
            string Serial(int n) => n.ToString(CultureInfo.InvariantCulture);

            if (game.Context.Services.TryGet(out IncidentState inc) && inc.Configured)
            {
                HashSet<string> s = Set(NoticeSources.IncidentOpen);
                foreach (OpenIncident o in inc.Open) s.Add(Serial(o.Serial));
            }

            if (game.Context.Services.TryGet(out ContractState con) && con.Configured)
            {
                HashSet<string> offers = Set(NoticeSources.ContractOffer);
                foreach (ContractOffer o in con.Offers) offers.Add(o.Id);
                HashSet<string> due = Set(NoticeSources.ContractDue);
                long lead = kinds.OfSource(NoticeSources.ContractDue).Lead * 60L;
                foreach (ContractRun r in con.Active)
                {
                    long left = r.Deadline - con.Now;
                    if (r.Definition.Goal != ContractGoal.Limit && r.Amount > 0 && r.Progress + 1e-9 < r.Amount && left >= 0 && left <= lead) due.Add(Serial(r.Serial));
                }
            }

            if (game.Context.Services.TryGet(out HonoursState hon) && hon.Configured)
            {
                HashSet<string> s = Set(NoticeSources.HonourProposal);
                foreach (HonourProposal p in hon.Proposals.Where(p => !p.Held)) s.Add(Serial(p.Id));
            }

            if (game.Context.Services.TryGet(out StorageState st))
            {
                HashSet<string> s = Set(NoticeSources.StorageFull);
                foreach (StorageLayout layout in st.Layouts)
                {
                    foreach (Facility f in layout.Facilities.Where(f => !f.Unlimited && st.AlertOf(StorageState.FacilityKey(f)) == FillAlert.Full)) s.Add(StorageState.FacilityKey(f));
                    for (int i = 0; i < layout.Stock.Catalog.Count; i++)
                    {
                        string key = StorageState.ItemKey(layout.Stock, new ItemId(i));
                        if (st.AlertOf(key) == FillAlert.Full) s.Add(key);
                    }
                }
            }

            if (game.Context.Services.TryGet(out UpgradeState up) && game.Context.Services.TryGet(out EconomyState eco))
            {
                HashSet<string> s = Set(NoticeSources.UpgradeReady);
                foreach (UpgradeDefinition d in up.Definitions)
                {
                    if (!up.IsOffered(d) || !up.CanOrder(d.Id)) continue;
                    double factor = Math.Pow(d.CostGrowth, up.GetLevel(d.Id));
                    bool covered = true;
                    for (int i = 0; i < d.BaseCost.Count && covered; i++) covered = eco.Base.Get(d.BaseCost[i].Item) + 1e-9 >= d.BaseCost[i].Amount * factor;
                    if (covered) s.Add(d.Id);
                }
            }

            if (game.Context.Services.TryGet(out ResearchState res) && res.Configured)
            {
                HashSet<string> s = Set(NoticeSources.ResearchIdle);
                if (res.Started && res.Studying == null && res.Analysts > 0 && res.Files.Any(f => res.StatusOf(f) == ResearchStatus.Available)) s.Add("idle");
            }

            return truth;
        }

        private static HashSet<string> NtHeld(NoticeTrayModel tray, string source)
            => new HashSet<string>(tray.All.Where(r => r.Held && r.Kind.Source == source).Select(r => r.Subject), StringComparer.Ordinal);
    }
}
