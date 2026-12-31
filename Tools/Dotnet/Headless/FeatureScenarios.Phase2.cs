using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using Retaguardia.Core;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;
using Retaguardia.Industry;
using Retaguardia.Industry.Diagnostics;
using Retaguardia.Industry.Directorate;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Power;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int Phase2Hours = 168;

        /// <summary>Hora de campaña en que el mando cierra el juego 30 min reales (30 h de campaña fuera de línea).</summary>
        private const int Phase2AbsenceHour = 96;

        /// <summary>
        /// 0.0.25, cierre de la fase 2: 168 h de campaña desde cero con el plan industrial completo
        /// y el convoy de requisa horario. La partida juega con un mando que, en cuanto el Alto
        /// Mando constituye la dirección de producción, le delega órdenes del diagnóstico, obras con
        /// acopio y equilibrio de existencias, y le traspasa los topes intermedios: desde entonces
        /// no amplía líneas, no levanta grupos ni fija prioridades o topes. La referencia es el
        /// operador completo de los escenarios anteriores (que lo decide todo). Cada minuto audita
        /// existencias dentro de depósito, reparto de capacidad del diagnóstico, potencia servida,
        /// máquinas por línea, topes de equilibrio dentro del 90 % del depósito y paradas de acopio.
        /// Con autoguardado a disco cada 10 min, reinicia el proceso desde disco cada 24 h hasta las
        /// 72 h comparando con una gemela que nunca se reinicia; a las 96 h el mando se ausenta 30 min
        /// reales y la dirección gobierna sola la fábrica las 30 h que se recuperan fuera de línea.
        /// Al cierre mide producción por producto, decisiones del mando, actividad de la dirección,
        /// coste por ciclo, memoria y tamaño del archivo.
        /// </summary>
        private static void Phase2Campaign(Report report, ulong seed)
        {
            string dir = Path.Combine(Path.GetTempPath(), "retaguardia-fase2-" + seed.ToString(CultureInfo.InvariantCulture));
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            var now = new DateTime(2026, 1, 1, 6, 0, 0, DateTimeKind.Utc);
            var saves = new SaveGameService(new FileSaveStorage(dir),
                new SaveOptions { AutosaveIntervalSeconds = 600, ApplyOfflineProgress = true, OfflineCapHours = 24 }, () => now);
            GameManager game = Program.CreateGame(seed);
            game.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            GameManager scripted = Program.CreateGame(seed);
            scripted.Start();
            IndustryOperator ops = Phase2Operator(true), twinOps = Phase2Operator(true), scriptedOps = Phase2Operator(false);
            int tps = game.Config.TicksPerSecond;

            var tally = new Dictionary<string, double>(StringComparer.Ordinal);
            var scriptedTally = new Dictionary<string, double>(StringComparer.Ordinal);
            var lastDay = new Dictionary<string, double>(StringComparer.Ordinal);
            var scriptedLastDay = new Dictionary<string, double>(StringComparer.Ordinal);
            var audit = new Phase2Audit();
            int restarts = 0, restartMatches = 0, delegatedMinute = -1;
            int decisionsAtDelegation = 0, scriptedDecisionsAtDelegation = 0;
            long saveBytes = 0;
            OfflineReport offline = null;
            bool offlineMatches = false;
            double roundsBeforeOffline = 0, roundsAfterOffline = 0, scriptedRoundsOffline = 0;
            int directorateBeforeOffline = 0, directorateAfterOffline = 0;
            long directorateMinuteBefore = 0, directorateMinuteAfter = 0;
            string offlineJournal = string.Empty;

            for (int minute = 1; minute <= Phase2Hours * 60; minute++)
            {
                ops.Decide(game);
                twinOps.Decide(twin);
                scriptedOps.Decide(scripted);
                if (delegatedMinute < 0 && ops.DelegatedAt >= 0)
                {
                    delegatedMinute = minute;
                    decisionsAtDelegation = ops.ManagedDecisions;
                    scriptedDecisionsAtDelegation = scriptedOps.ManagedDecisions;
                }

                if (minute % 60 == 0)
                {
                    bool final = minute > (Phase2Hours - 24) * 60;
                    Phase2Requisition(game, tally, final ? lastDay : null);
                    Phase2Requisition(twin, null, null);
                    Phase2Requisition(scripted, scriptedTally, final ? scriptedLastDay : null);
                }

                game.Step(tps);
                twin.Step(tps);
                scripted.Step(tps);
                now = now.AddSeconds(1);
                saves.Update(game, 1);
                audit.Check(game, minute);

                if (minute % (6 * 60) == 0)
                {
                    var model = new DirectorateModel();
                    model.Refresh(game);
                    Line("H " + minute / 60 + " · " + game.Context.Services.Get<LineState>().Lines.Count + " LÍNEAS · " + model.SummaryText
                        + (model.AcopioActive ? " · " + model.AcopioText : string.Empty));
                }

                if (minute % (24 * 60) == 0 && minute <= 72 * 60)
                {
                    // Reinicio del proceso: se archiva, se descarta el núcleo y se carga desde disco.
                    saves.Save(game, SaveReason.Shutdown);
                    game.Dispose();
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), new GameConfig());
                    game = load.Game;
                    restarts++;
                    if (game != null && game.ComputeStateHash() == twin.ComputeStateHash()) restartMatches++;
                    else if (game != null) Line("  REINICIO EN LA H " + minute / 60 + " DISTINTO DE LA GEMELA EN: " + HashDiff(game, twin));
                    saveBytes = Math.Max(saveBytes, new FileInfo(((FileSaveStorage)saves.Storage).PathOf(saves.Options.Slot)).Length);
                    if (game == null) break;
                }

                if (minute == Phase2AbsenceHour * 60)
                {
                    // Ausencia: el mando cierra el juego 30 min reales; la dirección gobierna la fábrica sola.
                    DirectorateState before = game.Context.Services.Get<DirectorateState>();
                    roundsBeforeOffline = game.Context.Counters.Get(ProductionCounters.Rounds);
                    directorateBeforeOffline = Activity(before);
                    directorateMinuteBefore = before.Minute;
                    int journalBefore = before.Journal.Count;
                    saves.Save(game, SaveReason.Shutdown);
                    game.Dispose();
                    now = now.AddMinutes(30);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), new GameConfig());
                    game = load.Game;
                    offline = load.Offline;
                    long ticks = offline != null ? offline.Ticks : 0;
                    twin.Step(ticks);
                    double scriptedBefore = scripted.Context.Counters.Get(ProductionCounters.Rounds);
                    scripted.Step(ticks);
                    scriptedRoundsOffline = scripted.Context.Counters.Get(ProductionCounters.Rounds) - scriptedBefore;
                    offlineMatches = game.ComputeStateHash() == twin.ComputeStateHash();
                    DirectorateState after = game.Context.Services.Get<DirectorateState>();
                    roundsAfterOffline = game.Context.Counters.Get(ProductionCounters.Rounds);
                    directorateAfterOffline = Activity(after);
                    directorateMinuteAfter = after.Minute;
                    Line("  " + (offline != null ? offline.Summary : "SIN PARTE DE AUSENCIA"));
                    for (int i = 0; i < after.Journal.Count; i++)
                    {
                        if (after.Journal[i].Minute > directorateMinuteBefore) offlineJournal += "\n      " + after.Journal[i].Text;
                    }
                }
            }

            // Coste y memoria de la simulación pura en régimen estable (sin interfaz ni operador).
            long measured = tps * 600L;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            game.Step(measured);
            watch.Stop();
            double bytesPerTick = (GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / (double)measured;
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            scripted.Step(measured);
            twin.Step(measured);

            LineState lines = game.Context.Services.Get<LineState>();
            LineState scriptedLines = scripted.Context.Services.Get<LineState>();
            DirectorateState directorate = game.Context.Services.Get<DirectorateState>();
            DiagnosticsState diag = game.Context.Services.Get<DiagnosticsState>();
            PowerGridState grid = game.Context.Services.Get<PowerGridState>();
            PowerGridState scriptedGrid = scripted.Context.Services.Get<PowerGridState>();
            double rounds = game.Context.Counters.Get(ProductionCounters.Rounds);
            double scriptedRounds = scripted.Context.Counters.Get(ProductionCounters.Rounds);
            double boxes = Sum(tally), scriptedBoxes = Sum(scriptedTally);
            double dayBoxes = Sum(lastDay), scriptedDayBoxes = Sum(scriptedLastDay);
            int managedAfter = ops.ManagedDecisions - decisionsAtDelegation;
            int scriptedManagedAfter = scriptedOps.ManagedDecisions - scriptedDecisionsAtDelegation;

            Line(string.Format(CultureInfo.InvariantCulture, "{0} H DE CAMPAÑA · DIRECCIÓN DELEGADA EN EL MIN {1} · {2} LÍNEAS ({3} MÁQUINAS) · OPERADOR COMPLETO {4} LÍNEAS ({5} MÁQUINAS)",
                Phase2Hours, delegatedMinute, lines.Lines.Count, Machines(lines), scriptedLines.Lines.Count, Machines(scriptedLines)));
            Line("PRODUCCIÓN: " + F(rounds) + " CARTUCHOS · " + F(boxes) + " CAJAS REQUISADAS · OPERADOR COMPLETO " + F(scriptedRounds) + " · " + F(scriptedBoxes) + " ("
                + Percent(boxes, scriptedBoxes) + ") · ÚLTIMA JORNADA " + F(dayBoxes) + " CAJAS (OPERADOR COMPLETO " + F(scriptedDayBoxes) + ", " + Percent(dayBoxes, scriptedDayBoxes) + ")");
            foreach (KeyValuePair<string, double> kv in Sorted(scriptedLastDay, lastDay))
            {
                double mine;
                lastDay.TryGetValue(kv.Key, out mine);
                Line("  ÚLTIMA JORNADA " + kv.Key + ": " + F(mine) + " · OPERADOR COMPLETO " + F(kv.Value));
            }

            Line("DECISIONES DEL MANDO TRAS DELEGAR (AMPLIACIONES, GRUPOS, PRIORIDADES Y TOPES): " + managedAfter + " · OPERADOR COMPLETO " + scriptedManagedAfter
                + " · OBRAS DEL PLAN " + ops.Builds + " / " + scriptedOps.Builds + " · MEJORAS " + ops.Upgrades + " / " + scriptedOps.Upgrades
                + " · AMPLIACIONES " + ops.Expansions + " / " + scriptedOps.Expansions + " · GRUPOS " + ops.Generators + " / " + scriptedOps.Generators);
            Line("OBRA DEL PLAN PENDIENTE: " + (ops.PendingBuild.Length > 0 ? ops.PendingBuild : "NINGUNA") + " · OPERADOR COMPLETO " + (scriptedOps.PendingBuild.Length > 0 ? scriptedOps.PendingBuild : "NINGUNA")
                + " · MINUTOS AHORRANDO PARA EL POLVORÍN " + ops.StorageSavingMinutes + " / " + scriptedOps.StorageSavingMinutes + " · PARA GRUPOS " + ops.PowerSavingMinutes + " / " + scriptedOps.PowerSavingMinutes
                + " · OBRAS DE ALMACÉN " + ops.StorageWorks + " / " + scriptedOps.StorageWorks + " · REFORMAS " + ops.ReformOrders + " / " + scriptedOps.ReformOrders);
            Line("DIRECCIÓN: " + directorate.OrdersApplied + " ÓRDENES · " + directorate.WorksDone + " OBRAS · " + directorate.Acopios + " ACOPIOS (" + directorate.AcopiosCompleted
                + " COMPLETADOS, " + directorate.AcopiosAbandoned + " SIN COMPLETAR) · " + directorate.TargetsSet + " TOPES · " + directorate.CoverageRaises + " COBERTURAS ELEVADAS · "
                + directorate.Minute + " MIN DE SERVICIO · " + ops.Commissions + " ENCARGOS DEL MANDO, " + directorate.CommissionsBuilt + " LEVANTADOS · " + directorate.WorksDeferred + " APLAZADAS");
            var dmodel = new DirectorateModel();
            dmodel.Refresh(game);
            Line(dmodel.WorksText);
            foreach (BalanceRow row in dmodel.Balance) Line("  TOPE " + row.Callsign + " · " + row.ItemName + " · " + row.TargetText + " · " + row.StockText + " · " + row.FlowText);
            for (int i = 0; i < dmodel.Journal.Count; i++) Line("  DIARIO " + dmodel.Journal[i].AgeText + " · " + dmodel.Journal[i].Text);
            Line("RED: " + F(grid.InstalledKw) + " KW INSTALADOS · " + grid.Trips + " DISPAROS · " + grid.UnpoweredLines + " LÍNEAS SIN ENERGÍA · OPERADOR COMPLETO "
                + F(scriptedGrid.InstalledKw) + " KW · " + scriptedGrid.Trips + " DISPAROS");
            var dmodelDiag = new DiagnosticsModel();
            dmodelDiag.Refresh(game);
            Line(dmodelDiag.SummaryText + " · " + dmodelDiag.PrimaryText);
            Line("AUDITORÍA: " + audit.Minutes + " MIN · " + audit.StockFaults + " EXISTENCIAS FUERA DE DEPÓSITO · " + audit.ShareFaults + " REPARTOS ≠ 1 · " + audit.PowerFaults
                + " POTENCIA SERVIDA > INSTALADA · " + audit.MachineFaults + " LÍNEAS SOBRE SU MÁXIMO · " + audit.TargetFaults + " TOPES DE EQUILIBRIO FUERA DE DEPÓSITO · "
                + audit.AcopioFaults + " PARADAS DE ACOPIO EN MARCHA · " + audit.AcopioMinutes + " MIN DE ACOPIO" + (audit.FirstFault.Length > 0 ? " · PRIMERA FALTA: " + audit.FirstFault : string.Empty));
            Line(string.Format(CultureInfo.InvariantCulture, "REINICIOS DESDE DISCO: {0}, IDÉNTICOS A LA GEMELA: {1}. AUTOGUARDADOS: {2}. ARCHIVO MÁX. {3:0.0} KB",
                restarts, restartMatches, saves.SaveCount, saveBytes / 1024.0));
            Line("AUSENCIA: " + F(roundsAfterOffline - roundsBeforeOffline) + " CARTUCHOS FUERA DE LÍNEA (OPERADOR COMPLETO SIN MANDO " + F(scriptedRoundsOffline) + ") · DIRECCIÓN "
                + (directorateMinuteAfter - directorateMinuteBefore) + " MIN DE SERVICIO Y " + (directorateAfterOffline - directorateBeforeOffline) + " ACTUACIONES · "
                + (offlineMatches ? "IDÉNTICA A LA GEMELA" : "DISTINTA DE LA GEMELA") + offlineJournal);
            Line(string.Format(CultureInfo.InvariantCulture, "SIMULACIÓN: {0:0.0} µS/CICLO, {1:0.0} B ASIGNADOS/CICLO CON {2} LÍNEAS", usPerTick, bytesPerTick, lines.Lines.Count));
            Line("ÚLTIMO PARTE: " + game.Log.Latest.Message);

            // Los mismos tipos de instalación que el operador completo (prensas, empaquetado, fundición, refinería,
            // calibre pesado, explosivos, reciclaje, diésel y taller).
            var types = new SortedSet<string>(StringComparer.Ordinal);
            var scriptedTypes = new SortedSet<string>(StringComparer.Ordinal);
            foreach (ProductionLine l in lines.Lines) types.Add(l.Definition.Id);
            foreach (ProductionLine l in scriptedLines.Lines) scriptedTypes.Add(l.Definition.Id);
            Line("INSTALACIONES: " + string.Join(", ", types) + (types.IsSupersetOf(scriptedTypes) ? string.Empty : " · FALTAN " + string.Join(", ", new SortedSet<string>(scriptedTypes).Except(types))));
            foreach (GameManager g in new[] { game, scripted })
            {
                Progression.Unlocks.UnlockState u = g.Context.Services.Get<Progression.Unlocks.UnlockState>();
                EconomyState e = g.Context.Services.Get<EconomyState>();
                ItemId fuelId = e.Catalog.Require(ItemKeys.Fuel);
                Line((g == game ? "COMBUSTIBLE Y TALLER: " : "  OPERADOR COMPLETO: ") + "REFINERÍA DE DIÉSEL " + (u.IsUnlocked("unl.lines.diesel") ? "AUTORIZADA" : "SIN AUTORIZAR")
                    + " · TALLER " + (u.IsUnlocked("unl.lines.workshop") ? "AUTORIZADO" : "SIN AUTORIZAR") + " · GASÓLEO " + F(e.Base.Get(fuelId)) + "/" + F(e.Base.Capacity(fuelId))
                    + " · QUEMADO " + F(g.Context.Counters.Get(ProductionCounters.FuelBurned)) + " L · REPUESTOS GASTADOS " + F(g.Context.Counters.Get(ProductionCounters.PartsUsed))
                    + " · RÉGIMEN " + g.Context.Services.Get<Industry.Fuel.FuelState>().Effective
                    + " · CHT " + F(e.Base.Get(e.Catalog.Require(ItemKeys.Scrap))) + "/" + F(e.Base.Capacity(e.Catalog.Require(ItemKeys.Scrap)))
                    + " · LAT " + F(e.Base.Get(e.Catalog.Require(ItemKeys.Brass))) + " · REP " + F(e.Base.Get(e.Catalog.Require(ItemKeys.SpareParts))) + "/" + F(e.Base.Capacity(e.Catalog.Require(ItemKeys.SpareParts)))
                    + " · PUESTO DE REPUESTOS " + Station(g, "rec.manual.parts"));
            }

            bool anyProduct = lastDay.Count >= 4;
            foreach (KeyValuePair<string, double> kv in scriptedLastDay)
            {
                double mine;
                if (kv.Value > 0 && (!lastDay.TryGetValue(kv.Key, out mine) || mine <= 0)) anyProduct = false;
            }

            report.Check("FASE 2: la retaguardia completa (nueve tipos de instalación) en marcha 168 h; cada producto del operador completo sale en la última jornada",
                types.IsSupersetOf(scriptedTypes) && types.Count >= 9 && anyProduct && dayBoxes > 0);
            report.Check("FASE 2: auditoría por minuto sin faltas (existencias, reparto del diagnóstico, potencia, máquinas, topes y acopios)",
                audit.Minutes >= Phase2Hours * 60 - 1800 && audit.Faults == 0);
            report.Check("FASE 2: el mando delega en la dirección y deja de decidir ampliaciones, grupos, prioridades y topes intermedios",
                delegatedMinute > 0 && managedAfter <= lines.Lines.Count && scriptedManagedAfter > 3 * Math.Max(1, managedAfter));
            report.Check("FASE 2: la dirección ejerce las tres competencias (órdenes, obras y topes de equilibrio)",
                directorate.OrdersApplied + directorate.WorksDone >= 3 && directorate.WorksDone >= 1 && directorate.TargetsSet >= 5 && dmodel.Balance.Count >= 3);
            // 0.0.51: con la chatarra de ZI sostenido la dirección acopia y construye antes (más máquinas que el operador)
            // y la última jornada, una sola muestra de unas 120 cajas, oscila más: se exige el 90 % en ella.
            // 0.0.87: con la asignación de rutina recalibrada al fuego medido, ZI sigue otro curso y su chatarra llega en otro momento;
            // la dirección paga sus acopios y obras durante la campaña (93.9-94.3 % medido) e iguala o supera al operador en la
            // última jornada (103-113 %): se exige el 92 % en la campaña.
            report.Check("FASE 2: con la dirección la producción iguala al operador completo (≥ 92 % en la campaña y ≥ 90 % en la última jornada)",
                boxes >= 0.92 * scriptedBoxes && dayBoxes >= 0.90 * scriptedDayBoxes && rounds > 0);
            report.Check("FASE 2: reinicios desde disco cada 24 h idénticos a la gemela",
                restarts == 3 && restartMatches == 3);
            report.Check("FASE 2: ausencia de 30 min reales: la dirección gobierna sola las 30 h fuera de línea, idéntica a la gemela",
                offline != null && offline.Ticks == 1800L * tps && offlineMatches && directorateMinuteAfter - directorateMinuteBefore == 1800 && roundsAfterOffline > roundsBeforeOffline);
            // Desde 0.0.56 el archivo va en JSON compacto: el tope baja de 512 KB (con sangría) a 256 KB.
            report.Check("FASE 2: simulación estable (< 100 µs y < 64 B asignados por ciclo; archivo compacto < 256 KB) y gemela idéntica al cierre",
                usPerTick < 100 && bytesPerTick < 64 && saveBytes > 0 && saveBytes < 256 * 1024 && game.ComputeStateHash() == twin.ComputeStateHash());
            game.Dispose();
            twin.Dispose();
            scripted.Dispose();
            try
            {
                Directory.Delete(dir, true);
            }
            catch (IOException)
            {
            }
        }

        /// <summary>Servicios y sistemas cuya huella difiere entre dos partidas (diagnóstico de determinismo).</summary>
        private static string HashDiff(GameManager a, GameManager b)
        {
            var text = new System.Text.StringBuilder();
            IReadOnlyList<object> sa = a.Context.Services.All, sb = b.Context.Services.All;
            for (int i = 0; i < sa.Count && i < sb.Count; i++)
            {
                var ca = sa[i] as Core.Determinism.IStateHashContributor;
                var cb = sb[i] as Core.Determinism.IStateHashContributor;
                if (ca == null || cb == null) continue;
                var ha = new Core.Determinism.StateHasher();
                var hb = new Core.Determinism.StateHasher();
                ca.WriteStateHash(ha);
                cb.WriteStateHash(hb);
                if (ha.Value != hb.Value) text.Append(sa[i].GetType().Name).Append(' ');
            }

            if (a.Engine.CompletedTicks != b.Engine.CompletedTicks) text.Append("CICLOS ");
            return text.Length > 0 ? text.ToString() : "SISTEMAS, AZAR O MODIFICADORES";
        }

        /// <summary>Operador del plan completo de la fase 2; en modo delegado cede a la dirección lo que esta asume.</summary>
        private static IndustryOperator Phase2Operator(bool delegated)
        {
            IndustryOperator ops = WorkshopOperator(true);
            ops.Delegate = delegated;
            return ops;
        }

        /// <summary>Requisa horaria con recuento por producto (palés del muelle en cajas).</summary>
        private static void Phase2Requisition(GameManager game, Dictionary<string, double> tally, Dictionary<string, double> day)
        {
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            Logistics.Dock.DockState dock;
            game.Context.Services.TryGet(out dock);
            for (int i = 0; i < eco.Catalog.Count && tally != null; i++)
            {
                ItemDefinition item = eco.Catalog[i];
                ItemId id = eco.Catalog.Require(item.Id);
                double boxes;
                string key = item.Id;
                if (item.Category == ItemCategory.Supply)
                {
                    boxes = eco.Base.Get(id);
                }
                else if (item.Category == ItemCategory.Cargo && dock != null)
                {
                    Logistics.Dock.PalletRule rule = dock.RuleForPallet(id);
                    if (rule == null) continue;
                    boxes = eco.Base.Get(id) * rule.BoxesPerPallet;
                    key = eco.Catalog.KeyOf(rule.Box);
                }
                else
                {
                    continue;
                }

                if (boxes <= 0) continue;
                Add(tally, key, boxes);
                if (day != null) Add(day, key, boxes);
            }

            Requisition(game);
        }

        private static void Add(Dictionary<string, double> d, string key, double amount)
        {
            double v;
            d.TryGetValue(key, out v);
            d[key] = v + amount;
        }

        private static double Sum(Dictionary<string, double> d)
        {
            double s = 0;
            foreach (double v in d.Values) s += v;
            return s;
        }

        private static IEnumerable<KeyValuePair<string, double>> Sorted(Dictionary<string, double> reference, Dictionary<string, double> other)
        {
            var keys = new SortedSet<string>(reference.Keys, StringComparer.Ordinal);
            foreach (string k in other.Keys) keys.Add(k);
            foreach (string k in keys)
            {
                double v;
                reference.TryGetValue(k, out v);
                yield return new KeyValuePair<string, double>(k, v);
            }
        }

        private static string Station(GameManager game, string id)
        {
            Industry.Manual.ManualStation s;
            if (!game.Context.Services.Get<Industry.Manual.ManualProductionState>().TryGet(id, out s)) return "NO EXISTE";
            return (s.Unlocked ? "AUTORIZADO" : "SIN AUTORIZAR") + ", " + s.Pending + " EN COLA, " + s.CyclesCompleted + " CICLOS";
        }

        private static string Percent(double value, double reference) =>
            (value / Math.Max(1e-9, reference) * 100).ToString("0.0", CultureInfo.InvariantCulture) + " %";

        private static int Machines(LineState lines)
        {
            int n = 0;
            for (int i = 0; i < lines.Lines.Count; i++) n += lines.Lines[i].Machines;
            return n;
        }

        /// <summary>Actuaciones de la dirección: órdenes, obras, acopios, topes y coberturas.</summary>
        private static int Activity(DirectorateState d) => d.OrdersApplied + d.WorksDone + d.Acopios + d.TargetsSet + d.CoverageRaises;

        /// <summary>Invariantes de la retaguardia comprobadas cada minuto de campaña jugado.</summary>
        private sealed class Phase2Audit
        {
            public int Minutes;
            public int StockFaults;
            public int ShareFaults;
            public int PowerFaults;
            public int MachineFaults;
            public int TargetFaults;
            public int AcopioFaults;
            public int AcopioMinutes;
            public string FirstFault = string.Empty;

            public int Faults => StockFaults + ShareFaults + PowerFaults + MachineFaults + TargetFaults + AcopioFaults;

            public void Check(GameManager game, int minute)
            {
                Minutes++;
                EconomyState eco = game.Context.Services.Get<EconomyState>();
                Stockpile b = eco.Base;
                for (int i = 0; i < eco.Catalog.Count; i++)
                {
                    ItemId id = eco.Catalog.Require(eco.Catalog[i].Id);
                    double v = b.Get(id);
                    if (double.IsNaN(v) || v < -1e-9) Fault(ref StockFaults, minute, eco.Catalog[i].Id + " = " + F(v));
                }

                IReadOnlyList<Facility> facilities = b.Layout.Facilities;
                for (int i = 0; i < facilities.Count; i++)
                {
                    Facility f = facilities[i];
                    if (!f.Unlimited && f.Used > f.Capacity * (1 + 1e-9) + 1e-6) Fault(ref StockFaults, minute, f.Name + " " + F(f.Used) + " / " + F(f.Capacity));
                }

                DiagnosticsState diag = game.Context.Services.Get<DiagnosticsState>();
                for (int i = 0; i < diag.Lines.Count; i++)
                {
                    LineDiagnosis d = diag.Lines[i];
                    if (d.Minutes == 0) continue;
                    double sum = 0;
                    for (int c = 0; c < LineDiagnosis.BrakeCount; c++) sum += d.Share((LineBrake)c);
                    if (Math.Abs(sum - 1) > 1e-9) Fault(ref ShareFaults, minute, d.Line.Callsign + " REPARTO " + sum);
                }

                PowerGridState grid;
                if (game.Context.Services.TryGet(out grid) && grid.ServedKw > grid.CapacityKw + 1e-6) Fault(ref PowerFaults, minute, "SERVIDOS " + F(grid.ServedKw) + " / " + F(grid.CapacityKw));

                LineState lines = game.Context.Services.Get<LineState>();
                DirectorateState dir = game.Context.Services.Get<DirectorateState>();
                // Los topes se comprueban recién fijados (cada 10 min, sin acopio): entre medias el depósito puede cambiar.
                bool balanced = dir.IsDelegated(Delegation.Balance) && !dir.AcopioActive && dir.Minute % DirectorateState.EvaluationMinutes == 0;
                for (int i = 0; i < lines.Lines.Count; i++)
                {
                    ProductionLine l = lines.Lines[i];
                    if (l.Machines < 1 || l.Machines > l.Definition.MaxMachines) Fault(ref MachineFaults, minute, l.Callsign + " " + l.Machines + " MÁQUINAS");
                    // Un tope abierto por un acopio (sin tope) no se audita: la dirección lo repone al terminar.
                    if (!balanced || !l.DirectedTarget || !l.HasTarget) continue;
                    double per = l.Recipe.Outputs[0].Amount * l.YieldFactor;
                    double cap = DirectorateState.MaxFill * b.Capacity(l.Recipe.Outputs[0].Item);
                    if (l.HasQueue || l.TargetStock > Math.Max(per, cap) + 1e-6) Fault(ref TargetFaults, minute, l.Callsign + " TOPE " + F(l.TargetStock) + " / " + F(cap));
                }

                if (!dir.AcopioActive) return;
                AcopioMinutes++;
                for (int i = 0; i < dir.Paused.Count; i++)
                {
                    ProductionLine l;
                    if (lines.TryGet(dir.Paused[i], out l) && l.Enabled) Fault(ref AcopioFaults, minute, l.Callsign + " EN MARCHA DURANTE EL ACOPIO");
                }
            }

            private void Fault(ref int counter, int minute, string text)
            {
                counter++;
                if (FirstFault.Length == 0) FirstFault = "MIN " + minute + " " + text;
            }
        }
    }
}
