using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Recovery;
using Retaguardia.Combat.Threat;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Data;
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
        private const int RcMaxDays = 14;
        private const int RcRefillMinutes = 360;
        private const string RcSector = "sec.industrial_zone";
        private const int RcConvoyMinutes = 120;
        private const int RcDawn = 6 * 60;

        /// <summary>Seguimiento de la caída y la recaptura de ZI en una columna.</summary>
        private sealed class RecoveryLedger
        {
            public readonly bool Late;
            public int FallAt = -1, BackAt = -1, OrderAt = -1, MarchAt = -1, AssaultAt = -1, ResolvedAt = -1, ConsolidatedAt = -1, SecondOrderAt = -1, SecondResolvedAt = -1;
            public double StartInfected = -1, PeakInfected, InfectedAtOrder, InfectedBeforeResolve, InfectedAfterResolve = -1, ControlAtRecapture = -1, ControlAtConsolidated = -1;
            public string OccupiedText = string.Empty, OrderText = string.Empty, AssaultText = string.Empty, ResultText = string.Empty, ConsolidatedText = string.Empty, SecondText = string.Empty;
            public string FallenSitrep = string.Empty, ConsolidationSitrep = string.Empty;
            public Precedence OccupiedPrecedence, ResultPrecedence;
            public OrderRecaptureCommand Order, Second;
            public RecaptureOperation Operation;
            public int ReserveBefore, ReserveAfter, RoundsAtMarch, RoundsAtAssault, SquadsAtOrder;
            public double FuelBefore, FuelAfter, ChanceAtOrder;
            public RecaptureOutcome First = RecaptureOutcome.Cancelled, Then = RecaptureOutcome.Cancelled;
            public RecaptureRecord FirstRecord, SecondRecord;
            public Squad[] Force = new Squad[0];
            public bool ForceHome;
            public string[] Planning, Running, Consolidating;
            public bool PlanningSound, RunningSound, ConsolidatingSound;
            public readonly List<FormSquadCommand> Formed = new List<FormSquadCommand>();
            public int RepulsesAtResolve, PositionsInService = -1, StockAtConsolidated = -1;
            public Data.Definitions.SectorStatus BestAfter = Data.Definitions.SectorStatus.Fallen;
            public int FallAgainAt = -1;

            public RecoveryLedger(bool late) => Late = late;

            public bool Done => Late ? SecondResolvedAt > 0 : ConsolidatedAt > 0;
        }

        /// <summary>
        /// 0.0.47: caída y recuperación de sector en flujo real. Tres campañas con la misma semilla y
        /// amenaza natural, puestos con su sostenimiento, convoyes simulados cada 6 h y producción simulada
        /// de la base; la Zona Industrial (ZI) se queda sin convoyes desde el primer día hasta que se
        /// recupere y cae. PRONTA ordena la recaptura desde el panel RECAPTURA DEL SECTOR en cuanto la
        /// guarnición replegada vuelve a la reserva, con la fuerza propuesta reforzada hasta el éxito seguro;
        /// la gemela la sigue y se guarda y carga con la fuerza en marcha. TARDÍA deja crecer la infestación
        /// hasta que dos escuadras de fusileros no tienen ninguna probabilidad, las manda igualmente, sufre el
        /// rechazo y después ordena un asalto deliberado con toda la fuerza que admite el sector. Comprueba la
        /// ocupación y la infestación, la orden (hombres, material, plazas), las fases con sus tiempos y el
        /// gasto de munición, la recaptura (estado, control, guarnición, puesto reabierto, presión, flancos),
        /// la consolidación, la vuelta de los convoyes y de los zapadores, el rechazo con sus bajas y lo que
        /// baja la infestación, el panel, el parte de situación, la gemela y el coste.
        /// </summary>
        /// <summary>
        /// Si el vecino lleva presión atribuible a <paramref name="sector"/>. La de su otro flanco caído no cuenta
        /// (0.0.51: otro sector puede caer en la campaña sin que la recaptura deje de devolver la presión).
        /// </summary>
        private static bool FlankPressureFrom(FrontSector sector, FrontSector neighbour, double step)
        {
            FrontSector other = neighbour.Left == sector ? neighbour.Right : neighbour.Left;
            double expected = 1 + (other != null && other.Fallen ? step : 0);
            return sector.Fallen || neighbour.Pressure > expected + 1e-9;
        }

        private static void Recovery(Report report, ulong seed)
        {
            GameManager prompt = Program.CreateGame(seed);
            GameManager late = Program.CreateGame(seed);
            GameManager twin = Program.CreateGame(seed);
            foreach (GameManager g in new[] { prompt, late, twin })
            {
                g.Start();
                g.Step(1);
            }

            var ledgers = new Dictionary<GameManager, RecoveryLedger> { [prompt] = new RecoveryLedger(false), [late] = new RecoveryLedger(true), [twin] = new RecoveryLedger(false) };
            int tps = prompt.Config.TicksPerSecond;
            GameCatalog catalog = prompt.Context.Services.Get<GameCatalog>();
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1, lastMinute = 0;
            string reloadState = string.Empty;
            for (int minute = 1; minute <= RcMaxDays * 1440; minute++)
            {
                lastMinute = minute;
                foreach (GameManager g in new[] { prompt, late, twin })
                {
                    RecoveryLedger l = ledgers[g];
                    RecoverySupplyOf(g, minute, l);
                    RecoveryOrdersOf(g, minute, l);
                }

                foreach (GameManager g in new[] { prompt, late, twin }) g.Step(tps);
                ObserveRecovery(prompt, minute, ledgers[prompt]);
                ObserveRecovery(late, minute, ledgers[late]);
                ObserveRecovery(twin, minute, ledgers[twin]);

                // Gemela guardada y cargada con la fuerza de PRONTA en marcha.
                RecoveryLedger lt = ledgers[twin];
                if (!reloaded && lt.MarchAt > 0 && minute == lt.MarchAt + 20)
                {
                    reloaded = true;
                    reloadMinute = minute;
                    RecoveryState a = twin.Context.Services.Get<RecoveryState>();
                    reloadState = a.SitrepClause();
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                    bool sameHash = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    RecoveryState b = loaded ? load.Game.Context.Services.Get<RecoveryState>() : null;
                    bool sameOp = b != null && b.Operations.Count == 1 && a.Operations.Count == 1 && b.Operations[0].Phase == a.Operations[0].Phase
                        && Math.Abs(b.Operations[0].Remaining - a.Operations[0].Remaining) < 1e-9 && b.Operations[0].Squads.Select(q => q.Id).SequenceEqual(a.Operations[0].Squads.Select(q => q.Id))
                        && b.Operations[0].Squads.All(q => q.InOperation && q.Status == SquadStatus.Moving) && a.SitrepClause() == b.SitrepClause();
                    reloadMatches = loaded && sameHash && sameOp;
                    if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA") + (sameOp ? string.Empty : " · OPERACIÓN DISTINTA");
                    twin.Dispose();
                    twin = load.Game;
                    ledgers[twin] = lt;
                    lt.Operation = b != null && b.Operations.Count == 1 ? b.Operations[0] : null;
                    lt.Force = lt.Operation != null ? lt.Operation.Squads.ToArray() : new Squad[0];
                }

                RecoveryLedger lp = ledgers[prompt], ll = ledgers[late];
                if (lp.Done && ll.Done && minute >= lp.ConsolidatedAt + 1440 && minute >= ll.SecondResolvedAt + 120) break;
            }

            RecoveryLedger p = ledgers[prompt], t = ledgers[late];
            PerimeterState pp = prompt.Context.Services.Get<PerimeterState>(), pl = late.Context.Services.Get<PerimeterState>();
            FrontSector zi = pp.Find(RcSector), ziLate = pl.Find(RcSector);
            SectorIntegrityState ip = prompt.Context.Services.Get<SectorIntegrityState>();
            RecoveryState rp = prompt.Context.Services.Get<RecoveryState>(), rl = late.Context.Services.Get<RecoveryState>();
            OutpostState op = prompt.Context.Services.Get<OutpostState>();
            Outpost ziPost = op.Outposts.First(o => o.Sector.Id == RcSector);
            SectorIntegrity s = ip.Of(zi);
            int rebuilt = zi.Positions.Count(x => x.Built && x.Integrity > 0.5);
            int built = zi.Positions.Count(x => x.Built);
            double stock = 0;
            foreach (OutpostUpkeepLine line in ziPost.Lines) stock += ziPost.Stock.Get(line.Item);
            double transit = GarrisonState.TransitMinutes(zi);
            RecaptureRecord fr = t.FirstRecord;

            foreach (var col in new[] { ("PRONTA", p, rp), ("TARDÍA", t, rl) })
            {
                RecoveryLedger l = col.Item2;
                Line(col.Item1 + ": ZI CAÍDO " + Minute(l.FallAt) + " · GUARNICIÓN EN BASE " + Minute(l.BackAt) + " · INFESTACIÓN INICIAL " + RecoveryState.Count(l.StartInfected) + ", MÁXIMA "
                    + RecoveryState.Count(l.PeakInfected) + " · ORDEN " + Minute(l.OrderAt) + " (" + (l.Order != null ? RecoveryResults.Label(l.Order.Result) : "SIN ORDEN") + ", " + l.SquadsAtOrder + " ESCUADRAS, "
                    + RecoveryState.Count(l.InfectedAtOrder) + " INFECTADOS, ÉXITO ESTIMADO " + SectorIntegrityState.Percent(l.ChanceAtOrder) + ") · MARCHA " + Minute(l.MarchAt) + " · ASALTO "
                    + Minute(l.AssaultAt) + " · " + (l.ResolvedAt > 0 ? RecoveryState.OutcomeText(l.First) + " " + Minute(l.ResolvedAt) : "SIN RESOLVER"));
                Line("   " + col.Item3.TotalOrdered + " OPERACIONES · " + col.Item3.TotalRecaptured + " RECUPERADOS · " + col.Item3.TotalRepulsed + " RECHAZADOS · BAJAS " + col.Item3.TotalKilled + " MUERTOS, "
                    + (col.Item3.TotalEvacuated + col.Item3.TotalWounded) + " HERIDOS · " + RecoveryState.Count(col.Item3.TotalCleared) + " INFECTADOS BATIDOS");
            }

            int formed = p.Formed.Count(c => c.Result == GarrisonResult.Done);
            Line("PRONTA TRAS LA RECAPTURA: CONTROL " + SectorIntegrityState.Points(p.ControlAtRecapture) + " AL RECUPERAR CON " + p.PositionsInService + " POSICIONES EN SERVICIO, "
                + SectorIntegrityState.Points(p.ControlAtConsolidated) + " AL CONSOLIDAR (" + Minute(p.ConsolidatedAt) + ", DEPÓSITO " + p.StockAtConsolidated + " UNIDADES) · MEJOR ESTADO "
                + ip.Label(p.BestAfter) + " · " + formed + " ESCUADRAS FORMADAS PARA ZI · " + (p.FallAgainAt > 0 ? "CAE DE NUEVO " + Minute(p.FallAgainAt) : "EN PIE AL FINAL")
                + " · AHORA " + ip.Label(s.Status) + " " + SectorIntegrityState.IndexPercent(s.Index) + ", CONTROL " + SectorIntegrityState.Points(s.Control) + " · POSICIONES " + rebuilt + "/" + built
                + " EN SERVICIO · DEPÓSITO " + F(Math.Round(stock)) + " UNIDADES · " + zi.Squads.Count + " ESCUADRAS · PRESIÓN EN LOS VECINOS ×" + F(Math.Round(zi.Left.Pressure, 2)) + "/×"
                + F(Math.Round(zi.Right.Pressure, 2)));
            Line("TARDÍA, SEGUNDO INTENTO: " + (t.Second != null ? RecoveryResults.Label(t.Second.Result) + " " + Minute(t.SecondOrderAt) : "SIN ORDEN") + " · "
                + (t.SecondResolvedAt > 0 ? RecoveryState.OutcomeText(t.Then) + " " + Minute(t.SecondResolvedAt) : "SIN RESOLVER") + " · ZI " + (ziLate.Fallen ? "CAÍDO" : "EN PIE"));
            Line(p.OccupiedText.Length > 0 ? "[" + p.OccupiedPrecedence + "] " + p.OccupiedText : "SIN PARTE DE OCUPACIÓN");
            Line(p.OrderText.Length > 0 ? p.OrderText : "SIN PARTE DE ORDEN");
            Line(p.AssaultText.Length > 0 ? p.AssaultText : "SIN PARTE DE ASALTO");
            Line(p.ResultText.Length > 0 ? "[" + p.ResultPrecedence + "] " + p.ResultText : "SIN PARTE DE RECAPTURA");
            Line(p.ConsolidatedText.Length > 0 ? p.ConsolidatedText : "SIN PARTE DE CONSOLIDACIÓN");
            Line(t.ResultText.Length > 0 ? "[" + t.ResultPrecedence + "] " + t.ResultText : "SIN PARTE DE RECHAZO");
            Line(t.SecondText.Length > 0 ? t.SecondText : "SIN PARTE DEL SEGUNDO INTENTO");
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);
            foreach (var panel in new[] { ("PANEL ANTES DE LA ORDEN (PRONTA):", p.Planning), ("PANEL CON LA OPERACIÓN EN MARCHA (PRONTA):", p.Running), ("PANEL EN CONSOLIDACIÓN (PRONTA):", p.Consolidating) })
            {
                if (panel.Item2 == null) continue;
                Line(panel.Item1);
                foreach (string x in panel.Item2) Line("   " + x);
            }

            Line("PARTE DE SITUACIÓN CON ZI CAÍDO (TARDÍA): " + Clause(t.FallenSitrep, "SECTORES CAÍDOS: "));
            Line("PARTE DE SITUACIÓN EN CONSOLIDACIÓN (PRONTA): " + Clause(p.ConsolidationSitrep, "ZI RECUPERADO"));

            double ziTl = catalog.Sectors.Require(RcSector).ThreatLevel;
            report.Check("RECUPERACIÓN: ZI cae sin convoyes y queda ocupado: parte con la estimación de inteligencia, 40 infectados por nivel de amenaza que crecen con las horas",
                p.FallAt > 0 && Math.Abs(p.StartInfected - 40 * ziTl) < 3 && p.PeakInfected > p.StartInfected && p.OccupiedText.StartsWith("ZI: SECTOR OCUPADO", StringComparison.Ordinal)
                && p.OccupiedPrecedence >= Precedence.Priority && t.PeakInfected > p.InfectedAtOrder);
            report.Check("PANEL RECAPTURA DEL SECTOR: planes, fuerza propuesta con al menos el 85 % y la infestación prevista al asalto, material, reserva y ORDENAR",
                p.PlanningSound);
            RecoveryPlanDefinition pplan = p.Operation != null ? p.Operation.Plan : catalog.RecoveryPlans[0];
            report.Check("RECUPERACIÓN: el mando compara los planes y ordena el de más probabilidad con el asalto resuelto de día; la orden toma hombres de la reserva y material de la base;"
                + " la fuerza se alista, marcha y asalta en los tiempos del plan gastando munición",
                p.Order != null && p.Order.Result == RecoveryResult.Done && p.ReserveAfter < p.ReserveBefore && p.FuelAfter <= p.FuelBefore - pplan.Cost.AmountOf(catalog.Items.Require("res.fuel")) + 1e-6
                && Math.Abs(p.MarchAt - p.OrderAt - pplan.PrepHours * 60) <= 1 && Math.Abs(p.AssaultAt - p.MarchAt - transit) <= 1 && p.RoundsAtAssault < p.RoundsAtMarch && p.AssaultText.StartsWith("ZI: ASALTO DE RECAPTURA EN CURSO", StringComparison.Ordinal));
            double fallenStep = catalog.StatusOf(Retaguardia.Data.Definitions.SectorStatus.Fallen).Pressure;
            report.Check("RECUPERACIÓN: ZI recuperado con parte flash; vuelve en rojo con el control del plan, la fuerza queda de guarnición, el puesto se reabre y la presión vuelve al sector",
                p.First == RecaptureOutcome.Recaptured && p.ResultPrecedence == Precedence.Flash && p.ResultText.StartsWith("ZI: SECTOR RECUPERADO POR " + pplan.Name, StringComparison.Ordinal)
                && p.ResultText.Contains("PUESTO REABIERTO CON EL DEPÓSITO VACÍO") && p.ResultText.Contains("RUINAS ACONDICIONADAS: ") && p.PositionsInService > 0 && p.ControlAtRecapture >= pplan.Control - 1e-9 && p.Force.Length > 0 && p.Force.All(q => zi.Squads.Contains(q))
                && !op.IsAbandoned(zi.Sector) && op.Reopened == 1 && !FlankPressureFrom(zi, zi.Left, fallenStep) && !FlankPressureFrom(zi, zi.Right, fallenStep) && s.Recoveries == 1 && s.RecoveryText.StartsWith("RECUPERADO EL DÍA", StringComparison.Ordinal)
                && prompt.Context.Counters.Get(CombatCounters.SectorsRecaptured) == 1);
            report.Check("RECUPERACIÓN: ZI se sostiene toda la consolidación y sale de rojo; el convoy llega al puesto reabierto y el mando refuerza la guarnición con la reserva retenida",
                p.ConsolidatedAt > p.ResolvedAt && (p.FallAgainAt < 0 || p.FallAgainAt > p.ConsolidatedAt) && p.ConsolidatedText.StartsWith("ZI: CONSOLIDACIÓN DEL INTERIOR TERMINADA", StringComparison.Ordinal)
                && p.ControlAtConsolidated >= p.ControlAtRecapture + 20 && p.StockAtConsolidated > 0 && p.BestAfter <= Data.Definitions.SectorStatus.Amber && formed > 0);
            report.Check("RECUPERACIÓN TARDÍA: la infestación crece; dos escuadras sin opciones son rechazadas con bajas, la infestación baja en lo batido y la fuerza vuelve a base",
                t.First == RecaptureOutcome.Repulsed && t.ChanceAtOrder < 1e-9 && fr != null && fr.Killed + fr.Evacuated + fr.Wounded > 0 && fr.Cleared > 0
                && t.InfectedAfterResolve < t.InfectedBeforeResolve - 1 && t.ResultText.StartsWith("ZI: ASALTO DE RECAPTURA RECHAZADO", StringComparison.Ordinal) && t.ForceHome
                && t.RepulsesAtResolve == 1);
            report.Check("RECUPERACIÓN TARDÍA: segundo intento con asalto deliberado y toda la fuerza que admite el sector, resuelto",
                t.Second != null && t.Second.Result == RecoveryResult.Done && t.SecondResolvedAt > t.SecondOrderAt && t.SecondRecord != null && t.SecondRecord.Plan == "ASALTO DELIBERADO");
            report.Check("PANEL RECAPTURA DEL SECTOR: operación en curso con fase, avance y relación de fuerzas; tras la recaptura, consolidación, balance y asientos",
                p.RunningSound && p.ConsolidatingSound);
            report.Check("RECUPERACIÓN: el parte de situación lleva los sectores caídos y la consolidación",
                t.FallenSitrep.Contains("SECTORES CAÍDOS: ZI") && p.ConsolidationSitrep.Contains("ZI RECUPERADO, EN CONSOLIDACIÓN"));
            report.Check("RECUPERACIÓN: gemela guardada con la fuerza en marcha, idéntica hasta el final",
                reloadMatches && prompt.ComputeStateHash() == twin.ComputeStateHash());

            long measured = tps * 1440L;
            var watchModel = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++)
            {
                var m = new PerimeterModel();
                m.Select(RcSector);
                m.Refresh(late);
            }

            watchModel.Stop();
            double msRefresh = watchModel.Elapsed.TotalMilliseconds / 20;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            late.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON SECTORES CAÍDOS Y RECAPTURAS: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture)
                + " B/CICLO · REFRESCO DE LA PESTAÑA CON EL PANEL DE RECAPTURA " + msRefresh.ToString("0.00", CultureInfo.InvariantCulture) + " MS · " + (lastMinute / 1440) + " DÍAS DE CAMPAÑA");
            report.Check("RECUPERACIÓN: coste estable (< 45 µs y < 128 B por ciclo; refresco de la pestaña < 10 ms)", usPerTick < 45 && bytesPerTick < 128 && msRefresh < 10);
            prompt.Dispose();
            late.Dispose();
            twin.Dispose();
        }

        private static string Clause(string sitrep, string key)
        {
            int at = sitrep.IndexOf(key, StringComparison.Ordinal);
            return at >= 0 ? sitrep.Substring(at) : "SIN CLÁUSULA (" + sitrep + ")";
        }

        /// <summary>
        /// Minuto 1: centro de rutas y enlace. Cada 6 h, convoyes simulados (cada línea de cada puesto a 3 días
        /// de su gasto) salvo a ZI mientras no se haya recuperado, y producción simulada de la base (combustible,
        /// repuestos, chatarra y explosivo hasta un nivel de trabajo).
        /// </summary>
        private static void RecoverySupplyOf(GameManager g, int minute, RecoveryLedger l)
        {
            if (minute == 1)
            {
                UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently(PerimeterState.Unlock);
                return;
            }

            bool recovered = l.ResolvedAt > 0 && l.First == RecaptureOutcome.Recaptured || l.SecondResolvedAt > 0 && l.Then == RecaptureOutcome.Recaptured;
            int reopened = l.First == RecaptureOutcome.Recaptured ? l.ResolvedAt : l.SecondResolvedAt;
            bool convoy = recovered && minute == reopened + RcConvoyMinutes;
            if (minute % RcRefillMinutes != 0 && !convoy) return;
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            foreach (var (key, level) in new[] { ("res.fuel", 360.0), ("res.parts", 96.0), ("res.scrap", 480.0), ("res.explosive", 80.0) })
            {
                ItemId item = eco.Catalog.Require(key);
                if (eco.Base.Get(item) < level) eco.Base.SetAmount(item, level);
            }

            OutpostState outposts = g.Context.Services.Get<OutpostState>();
            if (!outposts.Initialized) return;
            foreach (Outpost o in outposts.Outposts)
            {
                if (o.Fallen) continue;
                if (o.Sector.Id == RcSector && !recovered) continue;
                if (convoy && o.Sector.Id != RcSector) continue;
                foreach (OutpostUpkeepLine line in o.Lines)
                {
                    double target = Math.Ceiling(o.RateOf(line, 1) * OutpostState.InitialDays);
                    if (o.Stock.Get(line.Item) < target) o.Stock.SetAmount(line.Item, target);
                }
            }
        }

        /// <summary>
        /// Órdenes de recaptura desde el panel. PRONTA (y su gemela): con la guarnición replegada ya en la
        /// reserva, la fuerza propuesta reforzada hasta el éxito seguro si caben plazas y hombres; ordena con
        /// al menos el 85 %. TARDÍA: espera a que dos escuadras de fusileros no tengan ninguna probabilidad y
        /// las manda; tras el rechazo y con la fuerza de vuelta, asalto deliberado con toda la fuerza posible.
        /// </summary>
        private static void RecoveryOrdersOf(GameManager g, int minute, RecoveryLedger l)
        {
            if (l.FallAt < 0) return;
            RecoveryState state = g.Context.Services.Get<RecoveryState>();
            FrontSector zi = g.Context.Services.Get<PerimeterState>().Find(RcSector);
            GarrisonState garrison = state.Garrison;

            // Con ZI caído, el mando retiene la reserva para la recaptura y la devuelve a la cobertura al cursar la orden
            // (TARDÍA, al cursar el segundo intento).
            if (minute == l.FallAt + 1 && garrison.AutoReplace) g.Enqueue(new SetAutoReplaceCommand(false));
            if (l.Late && l.Second != null && minute == l.SecondOrderAt + 1 && !garrison.AutoReplace) g.Enqueue(new SetAutoReplaceCommand(true));

            // PRONTA, recuperado ZI: prioridad de reemplazos al sector y, cada 30 min, escuadras de fusileros
            // hasta llenar sus plazas; la reserva vuelve a la cobertura con las plazas llenas o a las 24 h.
            if (!l.Late && l.ResolvedAt > 0 && l.First == RecaptureOutcome.Recaptured && minute > l.ResolvedAt)
            {
                if (minute == l.ResolvedAt + 1 && !zi.Fallen && garrison.Priority != zi) g.Enqueue(new SetReplacementPriorityCommand(RcSector));
                bool full = zi.Squads.Count >= zi.Definition.GarrisonSlots;
                if (!garrison.AutoReplace && (full || zi.Fallen || minute >= l.ResolvedAt + 1440))
                {
                    g.Enqueue(new SetAutoReplaceCommand(true));
                }
                else if (!garrison.AutoReplace && !zi.Fallen && minute % 30 == 0 && garrison.ReserveCount >= state.Catalog.Squads.Require("sqd.rifle").Men)
                {
                    var form = new FormSquadCommand(RcSector, "sqd.rifle");
                    g.Enqueue(form);
                    l.Formed.Add(form);
                }
            }
            if (l.BackAt < 0 || minute % 10 != 0) return;
            if (!zi.Fallen || state.OperationIn(zi) != null) return;
            var model = new PerimeterModel();
            model.Select(RcSector);
            model.Refresh(g);
            RecoveryPanel panel = model.Recovery;
            if (!panel.Visible || panel.Mode != RecoveryMode.Planning) return;
            bool second = false;
            if (!l.Late)
            {
                if (l.Order != null) return;

                // Doctrina: sin horda anunciada o en curso, se compara cada plan en el panel con la fuerza útil y se
                // elige el de más probabilidad cuyo asalto se resuelva con luz (consolidación de día).
                ThreatState intel;
                if (g.Context.Services.TryGet(out intel) && intel.Horde != null) return;
                string best = null;
                double bestChance = -1;
                foreach (RecoveryPlanDefinition plan in state.Catalog.RecoveryPlans)
                {
                    int resolve = (minute + 360 + (int)Math.Ceiling(RecoveryState.LeadMinutes(plan, zi) + plan.AssaultHours * 60)) % 1440;
                    if (resolve < RcDawn || resolve > RcDawn + 360) continue;
                    panel.SelectPlan(plan.Id);
                    panel.Suggest();
                    model.Refresh(g);
                    Strengthen(g, model, 1);
                    if (panel.CanOrder && panel.Chance > bestChance + 1e-9)
                    {
                        best = plan.Id;
                        bestChance = panel.Chance;
                    }
                }

                if (best == null || bestChance < RecoveryPanel.SuggestedChance) return;
                panel.SelectPlan(best);
                panel.Suggest();
                model.Refresh(g);
                Strengthen(g, model, 1);
                if (!panel.CanOrder) return;
                l.Planning = RecoveryPanelLines(model);
                l.PlanningSound = panel.Plans.Count == 2 && panel.Plans.Count(x => x.Selected) == 1 && panel.Force.All(r => r.Id != "sqd.mortar") && panel.Chance >= RecoveryPanel.SuggestedChance
                    && panel.InfestationText.Contains(" INFECTADOS EN EL INTERIOR · ") && panel.ForceText.Contains("INFESTACIÓN PREVISTA AL ASALTO") && panel.OddsText.StartsWith("RELACIÓN DE FUERZAS ", StringComparison.Ordinal)
                    && panel.GuideText.StartsWith("PARA EL 50 %: POTENCIA ", StringComparison.Ordinal) && panel.CostText.StartsWith("MATERIAL: ", StringComparison.Ordinal) && panel.OrderBlock.Length == 0
                    && panel.Alert && model.Sectors.First(r => r.Id == RcSector).StatusLine.Contains("SIN OPERACIÓN DE RECAPTURA") && model.SectorStatus.StatusText.Contains(" INFECTADOS OCUPAN EL INTERIOR");
            }
            else if (l.Order == null)
            {
                SquadDefinition rifle = state.Catalog.Squads.Require("sqd.rifle");
                RecoveryPlanDefinition hasty = state.Catalog.RecoveryPlans.Require("rcv.hasty");
                double power = 2 * RecoveryState.PowerOf(rifle, state.Garrison.ReserveFactor);
                double expected = state.Projected(state.Of(zi), RecoveryState.LeadMinutes(hasty, zi));
                if (RecoveryState.ChanceOf(RecoveryState.RatioOf(power, hasty, expected), hasty) > 0) return;
                foreach (RecoveryForceRow r in panel.Force.ToArray())
                {
                    for (int k = r.Count; k > 0; k--) panel.Remove(r.Id);
                }

                panel.Add("sqd.rifle");
                panel.Add("sqd.rifle");
                panel.SelectPlan(hasty.Id);
                model.Refresh(g);
                if (!panel.CanOrder) return;
            }
            else
            {
                if (l.Second != null || l.ResolvedAt < 0 || !l.ForceHome) return;
                panel.SelectPlan("rcv.deliberate");
                model.Refresh(g);
                Strengthen(g, model, 2);
                if (!panel.CanOrder) return;
                second = true;
            }

            EconomyState eco = g.Context.Services.Get<EconomyState>();
            int reserve = state.Garrison.ReserveCount;
            double fuel = eco.Base.Get(eco.Catalog.Require("res.fuel"));
            double chance = panel.Chance, infected = state.Of(zi).Infected;
            int squads = panel.ForceIds().Count;
            OrderRecaptureCommand cmd = RecoveryPanel.Order(g, panel);
            if (cmd == null) return;
            if (second)
            {
                l.Second = cmd;
                l.SecondOrderAt = minute;
                return;
            }

            l.Order = cmd;
            l.OrderAt = minute;
            l.ReserveBefore = reserve;
            l.FuelBefore = fuel;
            l.ChanceAtOrder = chance;
            l.InfectedAtOrder = infected;
            l.SquadsAtOrder = squads;
        }

        /// <summary>Añade la escuadra de más potencia que quepa mientras la probabilidad no llegue al objetivo (o, con 2, a toda la fuerza posible).</summary>
        private static void Strengthen(GameManager g, PerimeterModel model, double target)
        {
            RecoveryPanel panel = model.Recovery;
            GameCatalog catalog = g.Context.Services.Get<GameCatalog>();
            for (int guard = 0; guard < 12 && panel.Chance < target; guard++)
            {
                RecoveryForceRow best = null;
                double power = -1;
                foreach (RecoveryForceRow r in panel.Force)
                {
                    double v = RecoveryState.PowerOf(catalog.Squads.Require(r.Id), 1);
                    if (r.CanAdd && v > power)
                    {
                        best = r;
                        power = v;
                    }
                }

                if (best == null) break;
                panel.Add(best.Id);
                model.Refresh(g);
            }
        }

        private static string[] RecoveryPanelLines(PerimeterModel model)
        {
            RecoveryPanel p = model.Recovery;
            PerimeterSectorRow row = model.Sectors.First(r => r.Id == RcSector);
            var lines = new List<string> { row.Title + " · " + row.StatusLabel + " · " + row.StatusLine, model.SectorStatus.StatusText };
            if (p.InfestationText.Length > 0) lines.Add(p.InfestationText);
            if (p.ConsolidationText.Length > 0) lines.Add(p.ConsolidationText);
            foreach (RecoveryPlanRow plan in p.Plans) lines.Add((plan.Selected ? "[X] " : "[ ] ") + plan.Name + " · " + plan.Text);
            foreach (RecoveryForceRow f in p.Force) lines.Add(f.Count + " × " + f.Title + (f.CanAdd ? string.Empty : " · " + f.AddBlock));
            foreach (string x in new[] { p.ForceText, p.OddsText, p.GuideText, p.CostText, p.OutcomeText, p.OrderBlock, p.OperationText, p.OperationForce, p.CancelBlock, p.RecoveryText })
            {
                if (x.Length > 0) lines.Add(x);
            }

            lines.AddRange(p.History);
            if (p.TotalsText.Length > 0) lines.Add(p.TotalsText);
            return lines.ToArray();
        }

        /// <summary>Caída, ocupación, fases de la operación, resolución, consolidación y partes de ZI en una columna.</summary>
        private static void ObserveRecovery(GameManager g, int minute, RecoveryLedger l)
        {
            SectorIntegrityState integrity = g.Context.Services.Get<SectorIntegrityState>();
            if (!integrity.Active) return;
            RecoveryState state = g.Context.Services.Get<RecoveryState>();
            PerimeterState perimeter = g.Context.Services.Get<PerimeterState>();
            GarrisonState garrison = g.Context.Services.Get<GarrisonState>();
            FrontSector zi = perimeter.Find(RcSector);
            SectorIntegrity s = integrity.Of(zi);
            SectorInfestation inf = state.Of(zi);
            if (l.FallAt < 0 && zi.Fallen)
            {
                l.FallAt = minute;
            }

            if (l.FallAt > 0 && l.StartInfected < 0 && inf.Active)
            {
                l.StartInfected = inf.Infected;
                LogEntry e = g.Log.FindLatestContaining("ZI: SECTOR OCUPADO");
                l.OccupiedText = e.Message ?? string.Empty;
                l.OccupiedPrecedence = e.Precedence;
            }

            if (inf.Active) l.PeakInfected = Math.Max(l.PeakInfected, inf.Infected);
            if (l.FallAt > 0 && l.BackAt < 0 && garrison.Squads.All(q => q.Sector != zi)) l.BackAt = minute;
            if (zi.Fallen && l.FallenSitrep.Length == 0 && perimeter.LastSitrep.Contains("SECTORES CAÍDOS: ZI")) l.FallenSitrep = perimeter.LastSitrep;
            if (!zi.Fallen && inf.Consolidating(perimeter.Minute) && l.ConsolidationSitrep.Length == 0 && perimeter.LastSitrep.Contains("ZI RECUPERADO, EN CONSOLIDACIÓN")) l.ConsolidationSitrep = perimeter.LastSitrep;

            RecaptureOperation op = state.OperationIn(zi);
            if (l.Order != null && l.Operation == null && op != null && l.ResolvedAt < 0)
            {
                l.Operation = op;
                l.Force = op.Squads.ToArray();
                l.ReserveAfter = garrison.ReserveCount;
                EconomyState eco = g.Context.Services.Get<EconomyState>();
                l.FuelAfter = eco.Base.Get(eco.Catalog.Require("res.fuel"));
                l.OrderText = g.Log.FindLatestContaining("ORDEN DE RECAPTURA DE ZI").Message ?? string.Empty;
            }

            if (l.Operation != null && l.ResolvedAt < 0)
            {
                if (l.MarchAt < 0 && l.Operation.Phase == RecapturePhase.March)
                {
                    l.MarchAt = minute;
                    l.RoundsAtMarch = l.Force.Sum(q => q.Rounds);
                }

                if (l.MarchAt > 0 && minute == l.MarchAt + 15 && !l.Late && l.Running == null)
                {
                    var model = new PerimeterModel();
                    model.Select(RcSector);
                    model.Refresh(g);
                    RecoveryPanel p = model.Recovery;
                    l.Running = RecoveryPanelLines(model);
                    l.RunningSound = p.Visible && p.Mode == RecoveryMode.Operation && p.OperationText.StartsWith(l.Operation.Plan.Name + " · MARCHA A LA BASE DE PARTIDA · ASALTO EN ", StringComparison.Ordinal)
                        && p.Progress > 0 && p.Progress < 1 && p.OperationForce.Contains(" · RELACIÓN DE FUERZAS ") && p.CanCancel && p.Plans.Count == 0
                        && model.Sectors.First(r => r.Id == RcSector).StatusLine.Contains("RECAPTURA: MARCHA A LA BASE DE PARTIDA");
                }

                if (l.AssaultAt < 0 && l.Operation.Phase == RecapturePhase.Assault)
                {
                    l.AssaultAt = minute;
                    l.RoundsAtAssault = l.Force.Sum(q => q.Rounds);
                    l.AssaultText = g.Log.FindLatestContaining("ZI: ASALTO DE RECAPTURA EN CURSO").Message ?? string.Empty;
                    l.InfectedBeforeResolve = inf.Infected;
                }

                if (op == null)
                {
                    l.ResolvedAt = minute;
                    l.FirstRecord = state.History.Count > 0 ? state.History[state.History.Count - 1] : null;
                    l.First = l.FirstRecord != null ? l.FirstRecord.Outcome : RecaptureOutcome.Cancelled;
                    l.InfectedAfterResolve = inf.Infected;
                    LogEntry e = l.First == RecaptureOutcome.Recaptured ? g.Log.FindLatestContaining("ZI: SECTOR RECUPERADO POR") : g.Log.FindLatestContaining("ZI: ASALTO DE RECAPTURA RECHAZADO");
                    l.ResultText = e.Message ?? string.Empty;
                    l.ResultPrecedence = e.Precedence;
                    if (l.First == RecaptureOutcome.Recaptured) l.ControlAtRecapture = s.Control;
                    l.RepulsesAtResolve = inf.Repulses;
                    l.PositionsInService = zi.Positions.Count(x => x.Built && !x.Disabled);
                }
            }

            if (!l.Late && l.ResolvedAt > 0 && l.First == RecaptureOutcome.Recaptured)
            {
                if (!zi.Fallen && l.FallAgainAt < 0 && s.Status < l.BestAfter) l.BestAfter = s.Status;
                if (zi.Fallen && l.FallAgainAt < 0) l.FallAgainAt = minute;
            }

            if (l.ResolvedAt > 0 && !l.ForceHome && l.First == RecaptureOutcome.Repulsed && l.Force.All(q => garrison.Find(q.Id) == null)) l.ForceHome = true;

            if (!l.Late && l.ResolvedAt > 0 && l.First == RecaptureOutcome.Recaptured)
            {
                if (minute == l.ResolvedAt + 120 && l.Consolidating == null)
                {
                    var model = new PerimeterModel();
                    model.Select(RcSector);
                    model.Refresh(g);
                    RecoveryPanel p = model.Recovery;
                    l.Consolidating = RecoveryPanelLines(model);
                    l.ConsolidatingSound = p.Visible && p.Mode == RecoveryMode.Consolidating && !p.Alert && p.ConsolidationText.StartsWith("CONSOLIDACIÓN DEL INTERIOR: +", StringComparison.Ordinal)
                        && p.RecoveryText.StartsWith("RECUPERADO EL DÍA", StringComparison.Ordinal) && p.History.Count == 1 && p.History[0].Contains("ZI · " + l.Operation.Plan.Name + " · SECTOR RECUPERADO · R ")
                        && p.TotalsText.Contains("1 SECTOR RECUPERADO") && model.SectorStatus.StatusText.Contains("RECUPERADO UNA VEZ")
                        && model.Sectors.First(r => r.Id == RcSector).StatusLine.EndsWith(" · EN CONSOLIDACIÓN", StringComparison.Ordinal);
                }

                if (l.ConsolidatedAt < 0 && !inf.Consolidating(perimeter.Minute) && inf.ConsolidateUntil < 0 && minute > l.ResolvedAt)
                {
                    l.ConsolidatedAt = minute;
                    l.ControlAtConsolidated = zi.Fallen ? 0 : s.Control;
                    Outpost post = g.Context.Services.Get<OutpostState>().Outposts.First(o => o.Sector.Id == RcSector);
                    double stock = 0;
                    foreach (OutpostUpkeepLine line in post.Lines) stock += post.Stock.Get(line.Item);
                    l.StockAtConsolidated = (int)Math.Round(stock);
                    l.ConsolidatedText = g.Log.FindLatestContaining("ZI: CONSOLIDACIÓN DEL INTERIOR TERMINADA").Message ?? string.Empty;
                }
            }

            if (l.Second != null && l.SecondResolvedAt < 0 && state.OperationIn(zi) == null && minute > l.SecondOrderAt)
            {
                l.SecondResolvedAt = minute;
                l.SecondRecord = state.History.Count > 0 ? state.History[state.History.Count - 1] : null;
                l.Then = l.SecondRecord != null ? l.SecondRecord.Outcome : RecaptureOutcome.Cancelled;
                LogEntry e = l.Then == RecaptureOutcome.Recaptured ? g.Log.FindLatestContaining("ZI: SECTOR RECUPERADO POR") : g.Log.FindLatestContaining("ZI: ASALTO DE RECAPTURA RECHAZADO");
                l.SecondText = (l.SecondRecord != null ? "R " + RecoveryState.Ratio(l.SecondRecord.Ratio) + " (" + SectorIntegrityState.Percent(l.SecondRecord.Chance) + "): " : string.Empty) + (e.Message ?? string.Empty);
            }
        }
    }
}
