using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Morale;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Lines;
using Retaguardia.Presentation;
using Retaguardia.Progression.Executive;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int ExoDays = 5;
        private const int ExoUpgrade = 1440 + 100;
        private const int ExoSecond = 1440 + 110;
        private const int ExoRevoke = ExoSecond + 360;
        private const int ExoTwinSave = 1440 + 300;
        private const int ExoLapse = 3 * 1440 + 700;
        private const double ExoLapseFuel = 7;
        private const int ExoTopUp = 60;

        /// <summary>Lo que se mide de una línea del escenario del gabinete.</summary>
        private sealed class ExecutiveLedger
        {
            public readonly ResearchLedger Drive = new ResearchLedger(true);
            public readonly CommandCenterModel Tab = new CommandCenterModel();
            public bool Orders;
            public int Minutes, SlotFaults, GroupFaults, MeasureFaults, EndFaults, Probes, ProbeFaults, ReadyFaults, MoraleFaults, Refreshes, ReadOnlyBreaks;
            public int ConstitutedLogs = -1, Ended;
            public double JilCycles, FireRounds, JilWear;
            public int JilMinutes, JilSpeedFaults, FireMinutes, FireFaults;
            public long JilFrom = -1, JilTo = -1, FireFrom = -1, FireTo = -1;
            public readonly List<string> Results = new List<string>();
            public readonly Dictionary<string, ExecutiveOrderCommand> Issued = new Dictionary<string, ExecutiveOrderCommand>(StringComparer.Ordinal);
            public readonly List<(ExecutiveOrderCommand Cmd, double[] Before)> Charged = new List<(ExecutiveOrderCommand, double[])>();
            public int CostFaults, CostChecked;
            public ExecutiveOrderCommand SlotDenied, SlotDenied3, Exclusive, Revoke;
            public BuildLineCommand Build;
            public PurchaseUpgradeCommand Cabinet;
            public readonly List<string> CostNotes = new List<string>();
            public long RevokedAt = -1, LapsedAt = -1, LapseIssued = -1;
            public bool AfterLapse, AfterRevoke, RexAgain;
            public string LapseText = string.Empty, ShiftAfterText = string.Empty;
            public double ShiftRear = double.NaN, ShiftTerm = double.NaN;

            /// <summary>Estado de cada orden en el minuto anterior (para ver el cese y la vuelta a disponible).</summary>
            public readonly Dictionary<string, ExecutiveStatus> Last = new Dictionary<string, ExecutiveStatus>(StringComparer.Ordinal);
        }

        /// <summary>
        /// 0.0.65: órdenes ejecutivas con enfriamiento. Cinco días con la conducción del escenario de investigación y una
        /// prensa de cebado real; una línea CONTROL con la misma semilla sin órdenes. El mando cursa el rancho y el estudio
        /// en el primer minuto (la alerta se queda sin plaza), al cumplirse cursa la jornada intensiva y el fuego libre (la
        /// reconexión queda excluida), compra la oficina de enlace (tercera plaza y enfriamiento ×0,90), cursa convoyes,
        /// leva y fortificación, revoca la leva a las 6 h, vuelve a cursar el rancho al terminar su enfriamiento y deja
        /// caducar la alerta sin combustible para su mantenimiento. Comprueba plazas, exclusión, medidas en vigor y secuelas
        /// minuto a minuto, cese a su hora, enfriamiento con sus intentos denegados, coste, caducidad, revocación, la cadencia
        /// de la prensa y el gasto de munición frente a CONTROL, la moral de la secuela, una gemela, la pestaña MANDO y el coste.
        /// </summary>
        private static void Executive(Report report, ulong seed)
        {
            ExoWindow.JilFrom = ExoWindow.JilTo = ExoWindow.FireFrom = ExoWindow.FireTo = -1;
            GameManager a = Program.CreateGame(seed);
            a.Start();
            GameManager c = Program.CreateGame(seed);
            c.Start();
            int tps = a.Config.TicksPerSecond;
            var la = new ExecutiveLedger { Orders = true };
            var lc = new ExecutiveLedger();
            var lw = new ExecutiveLedger { Orders = true };
            GameManager twin = null;
            bool twinLoaded = false;
            string twinState = string.Empty;
            long twinAt = -1;
            for (int minute = 1; minute <= ExoDays * 1440; minute++)
            {
                ExoMinute(a, minute, la, tps, true, c);
                ExoMinute(c, minute, lc, tps, false, null);
                if (twin != null) ExoMinute(twin, minute, lw, tps, false, null);
                if (minute != ExoTwinSave) continue;
                var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                saves.Save(a, SaveReason.Manual);
                LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), a.Config);
                twin = load.Game;
                twinAt = a.Context.Services.Get<ExecutiveState>().Now;
                ExecutiveState ts = twin != null ? twin.Context.Services.Get<ExecutiveState>() : null;
                twinLoaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0 && ts != null && twin.ComputeStateHash() == a.ComputeStateHash();
                twinState = ts != null
                    ? ts.ActiveCount + " ÓRDENES EN VIGOR (" + string.Join(", ", ts.Orders.Where(o => o.Active).Select(o => o.Abbr)) + ") · "
                      + ts.Orders.Count(o => o.InAftermath) + " SECUELAS · " + ts.Orders.Count(o => o.Cooling) + " EN ENFRIAMIENTO"
                    : "CARGA " + load.Status;
            }

            bool twinEnd = twin != null && twin.ComputeStateHash() == a.ComputeStateHash();
            twin?.Dispose();

            ExecutiveState sa = a.Context.Services.Get<ExecutiveState>(), sc = c.Context.Services.Get<ExecutiveState>();
            ExecutiveOrder rex = Exo(sa, "REX"), pet = Exo(sa, "PET"), jil = Exo(sa, "JIL"), flb = Exo(sa, "FLB"), ler = Exo(sa, "LER"), amp = Exo(sa, "AMP"), pvc = Exo(sa, "PVC");
            ExecutiveOrder tfu = Exo(sa, "TFU");
            ExecutiveOrderCommand first = Issued(la, "REX"), second = Issued(la, "PET"), shift = Issued(la, "JIL"), fire = Issued(la, "FLB");

            Line("GABINETE: " + sa.Slots + " PLAZAS AL CIERRE (" + sa.Cabinet.Slots + " DEL CATÁLOGO) · ENFRIAMIENTO ×" + sa.CooldownFactor.ToString("0.00", CultureInfo.InvariantCulture)
                 + " · CURSADAS " + sa.TotalIssued + " · CUMPLIDAS " + sa.TotalExpired + " · REVOCADAS " + sa.TotalRevoked + " · CADUCADAS " + sa.TotalLapsed
                 + " · CONTROL CURSADAS " + sc.TotalIssued);
            foreach (string r in la.Results.Where(r => !r.Contains(": DENEGADA, EN ENFRIAMIENTO"))) Line("   " + r);
            foreach (ExecutiveOrder o in sa.Orders.Where(o => o.Issued > 0))
                Line("   " + o.Abbr + ": CURSADA " + o.Issued + (o.Issued == 1 ? " VEZ" : " VECES") + " · " + o.Minutes + " MIN EN VIGOR · ÚLTIMO CESE "
                     + (o.LastEnd == ExecutiveEnd.Expired ? "CUMPLIDA" : o.LastEnd == ExecutiveEnd.Revoked ? "REVOCADA" : "CADUCADA")
                     + (sa.StatusOf(o) == ExecutiveStatus.Cooldown ? " · EN ENFRIAMIENTO HASTA " + ExecutiveState.When(o.ReadyAt) : " · DISPONIBLE"));
            Line("JIL EN VIGOR " + la.JilMinutes + " MIN: CICLOS DE LA CEBADORA " + F(la.JilCycles) + " (CONTROL " + F(lc.JilCycles) + ") · DESGASTE +" + la.JilWear.ToString("0.000", CultureInfo.InvariantCulture)
                 + " (CONTROL +" + lc.JilWear.ToString("0.000", CultureInfo.InvariantCulture) + ")");
            Line("FLB EN VIGOR " + la.FireMinutes + " MIN: DISPAROS " + F(la.FireRounds) + " (CONTROL " + F(lc.FireRounds) + ")");
            Line("SECUELA DE JIL: MORAL DE RETAGUARDIA " + F(la.ShiftRear) + " · TÉRMINO «" + MoraleState.OrdersTerm + "» " + F(la.ShiftTerm));
            Line("   " + la.ShiftAfterText);
            Line("CEBADORA CONSTRUIDA EN LAS DOS LÍNEAS: " + (la.Build != null && la.Build.Status == LineOrderStatus.Done && lc.Build != null && lc.Build.Status == LineOrderStatus.Done ? "SÍ" : "NO")
                 + " · OFICINA DE ENLACE: " + (la.Cabinet != null && la.Cabinet.Succeeded ? "COMPRADA, NIVEL " + la.Cabinet.NewLevel : "SIN COMPRA")
                 + (la.CostNotes.Count > 0 ? " · COSTE: " + string.Join(" | ", la.CostNotes.Take(4)) : string.Empty));
            Line("LEVA REVOCADA EN EL MIN " + la.RevokedAt + ": " + (la.Revoke != null ? a.Log.FindLatestContaining("ORDEN EJECUTIVA LER REVOCADA").Message ?? string.Empty : "SIN ORDEN"));
            Line("ALERTA CADUCADA EN EL MIN " + la.LapsedAt + " (CURSADA EN EL " + la.LapseIssued + "): " + la.LapseText);
            Line("ENFRIAMIENTO: " + la.Probes + " INTENTOS DE VOLVER A CURSAR DENEGADOS · RANCHO CURSADO DE NUEVO: " + (la.RexAgain ? "SÍ" : "NO"));
            Line("GEMELA GUARDADA EN EL MIN " + twinAt + ": " + twinState);
            ExecutiveModel m = la.Tab.Executive;
            Line("PESTAÑA MANDO: " + m.HeaderText + " · " + m.ActiveText + " · " + m.TotalsText);
            foreach (ExecutiveOrderRow r in m.Rows.Take(3)) Line("   " + r.Abbr + " · " + r.StatusText + " · " + r.TermsText);

            report.Check("GABINETE: constituido con un solo parte en el primer minuto en cada línea; CONTROL no cursa ni rige ninguna orden",
                la.ConstitutedLogs == 1 && lc.ConstitutedLogs == 1 && sc.TotalIssued == 0 && lc.MeasureFaults == 0 && sc.Orders.All(o => !c.Context.Modifiers.HasSource(o.Source)));
            report.Check("PLAZAS: dos plazas del catálogo y la tercera con la oficina de enlace; nunca más órdenes en vigor que plazas y la orden sin plaza se deniega",
                la.SlotDenied != null && la.SlotDenied.Result == ExecutiveResult.NoSlot && la.SlotDenied.Detail.Contains("2 DE 2")
                && la.Cabinet != null && la.Cabinet.Succeeded && la.SlotDenied3 != null && la.SlotDenied3.Result == ExecutiveResult.NoSlot && la.SlotDenied3.Detail.Contains("3 DE 3") && sa.Slots == 3 && la.SlotFaults == 0);
            report.Check("EXCLUSIÓN: con la jornada intensiva en vigor la reconexión de la red se deniega; nunca dos órdenes del mismo grupo en vigor",
                la.Exclusive != null && la.Exclusive.Result == ExecutiveResult.Exclusive && la.Exclusive.Detail.StartsWith("EXCLUYENTE CON JIL", StringComparison.Ordinal) && la.GroupFaults == 0);
            report.Check("MEDIDAS: cada minuto rige la fuente de cada orden en vigor y la de cada secuela, y ninguna otra",
                la.Minutes > 0 && la.MeasureFaults == 0 && lw.MeasureFaults == 0);
            report.Check("VIGENCIA: cada orden cumplida cesa en su minuto tras su vigencia completa con su parte y su enfriamiento",
                la.Ended >= 6 && la.EndFaults == 0 && first != null && first.Result == ExecutiveResult.Ok && second != null && second.Result == ExecutiveResult.Ok);
            report.Check("ENFRIAMIENTO: cada intento de volver a cursar en enfriamiento se deniega; la orden vuelve a disponible en su minuto con su parte y se cursa de nuevo",
                la.Probes > 0 && la.ProbeFaults == 0 && la.ReadyFaults == 0 && la.RexAgain && rex.Issued == 2);
            report.Check("OFICINA DE ENLACE: tras la compra el enfriamiento de cada orden que cesa es el del catálogo ×0,90",
                Math.Abs(sa.CooldownFactor - 0.9) < 1e-9 && sa.CooldownMinutes(ler) == (long)Math.Round(ler.Definition.Cooldown * 0.9));
            report.Check("COSTE: cada orden cursada descuenta de Base Central exactamente su coste",
                la.CostChecked >= 6 && la.CostFaults == 0);
            report.Check("REVOCACIÓN: la leva revocada a las 6 h cesa con su secuela y el enfriamiento completo desde la revocación",
                la.Revoke != null && la.Revoke.Result == ExecutiveResult.Ok && ler.LastEnd == ExecutiveEnd.Revoked && la.AfterRevoke && sa.TotalRevoked == 1);
            report.Check("CADUCIDAD: la alerta sin combustible para la segunda hora caduca en su minuto con parte prioritario, secuela y enfriamiento",
                la.LapsedAt == la.LapseIssued + 120 && amp.LastEnd == ExecutiveEnd.Lapsed && la.AfterLapse && sa.TotalLapsed == 1);
            report.Check("CADENCIA: con la jornada intensiva la prensa marcha a ×1,20 de CONTROL cada minuto y completa más ciclos con más desgaste",
                la.JilMinutes >= jil.Definition.Duration - 1 && la.JilSpeedFaults == 0 && la.JilCycles > lc.JilCycles * 1.1 && la.JilWear > lc.JilWear);
            report.Check("FUEGO LIBRE: en vigor rige eficacia ×1,15 y consumo ×1,40 cada minuto y el frente gasta más munición que CONTROL",
                la.FireMinutes >= flb.Definition.Duration - 1 && la.FireFaults == 0 && la.FireRounds > lc.FireRounds);
            report.Check("MORAL: la secuela de la jornada intensiva resta 4 a la retaguardia con su término y nada al frente",
                Math.Abs(la.ShiftRear + 4) < 1e-9 && Math.Abs(la.ShiftTerm + 4) < 1e-9 && la.MoraleFaults == 0);
            report.Check("GABINETE: gemela guardada con órdenes en vigor, secuela y enfriamientos el día 2, idéntica hasta el final",
                twinLoaded && twinEnd);
            report.Check("PESTAÑA MANDO: gabinete, órdenes y diario sin alterar la partida",
                la.Refreshes > 0 && la.ReadOnlyBreaks == 0 && m.Visible && m.Rows.Count == 10 && m.Journal.Count > 0);

            // Coste: seis horas más con convoyes en vigor.
            ExoMinute(a, ExoDays * 1440 + 1, la, tps, false, null);
            a.Enqueue(new ExecutiveOrderCommand(pvc.Id, ExecutiveAction.Issue));
            a.Enqueue(new ExecutiveOrderCommand(tfu.Id, ExecutiveAction.Issue));
            long measured = 6L * 60 * tps;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            a.Step(measured);
            watch.Stop();
            double us = watch.Elapsed.TotalMilliseconds * 1000.0 / measured, perCycle = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            var model = new ExecutiveModel();
            var refresh = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++)
            {
                model.Refresh(a);
                model.Feedback = i.ToString(CultureInfo.InvariantCulture);
            }

            refresh.Stop();
            double ms = refresh.Elapsed.TotalMilliseconds / 20;
            Line("COSTE CON EL GABINETE DEL MANDO: " + us.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + perCycle.ToString("0.0", CultureInfo.InvariantCulture)
                 + " B/CICLO · REFRESCO DEL PANEL " + ms.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
            report.Check("GABINETE: coste estable (< 45 µs y < 128 B por ciclo; panel < 10 ms)", us < 45 && perCycle < 128 && ms < 10);
            a.Dispose();
            c.Dispose();
        }

        private static ExecutiveOrder Exo(ExecutiveState s, string abbr) => s.Orders.First(o => o.Abbr == abbr);

        private static ExecutiveOrderCommand Issued(ExecutiveLedger l, string abbr)
        {
            ExecutiveOrderCommand cmd;
            return l.Issued.TryGetValue(abbr, out cmd) ? cmd : null;
        }

        private static readonly string[] ExoStock = { "res.rations", "res.fuel", "res.parts", "res.scrap", "res.brass", "res.chemicals" };
        private static readonly double[] ExoFloor = { 400, 260, 40, 600, 80, 80 };

        /// <summary>Un minuto del escenario del gabinete: abasto, prensa, plan del mando y medidas.</summary>
        private static void ExoMinute(GameManager g, int minute, ExecutiveLedger l, int tps, bool tabs, GameManager control)
        {
            ExecutiveState s = g.Context.Services.Get<ExecutiveState>();
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            LineState lines = g.Context.Services.Get<LineState>();
            AmmunitionState ammo = g.Context.Services.Get<AmmunitionState>();
            if (minute == 1)
            {
                UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently("unl.lines.press");
                unlocks.GrantSilently("unl.power.grid");
                eco.Base.SetAmount(eco.Catalog.Require("res.brass"), 120);
                ItemId scrap = eco.Catalog.Require("res.scrap");
                if (eco.Base.Get(scrap) < 400) eco.Base.SetAmount(scrap, 400);
            }
            else if (minute == 2)
            {
                var build = new BuildLineCommand("line.press", "rec.auto.primer");
                g.Enqueue(build);
                l.Build = build;
            }

            // Abasto igual en las dos líneas: cada día a la misma hora, y la cebadora siempre con material y salida libre.
            if (minute % 1440 == ExoTopUp)
            {
                for (int i = 0; i < ExoStock.Length; i++)
                {
                    ItemId item = eco.Catalog.Require(ExoStock[i]);
                    if (eco.Base.Get(item) < ExoFloor[i]) eco.Base.SetAmount(item, ExoFloor[i]);
                }
            }

            if (minute % 60 == 0)
            {
                ItemId brass = eco.Catalog.Require("res.brass"), chem = eco.Catalog.Require("res.chemicals");
                if (eco.Base.Get(brass) < 40) eco.Base.SetAmount(brass, 80);
                if (eco.Base.Get(chem) < 40) eco.Base.SetAmount(chem, 80);
                eco.Base.SetAmount(eco.Catalog.Require("cmp.primer"), 0);
                foreach (ProductionLine p in lines.Lines)
                {
                    if (p.Wear >= 0.2 && !p.MaintenanceOrdered) g.Enqueue(new MaintainLineCommand(p.Key));
                }
            }

            if (minute == ExoLapse) eco.Base.SetAmount(eco.Catalog.Require("res.fuel"), ExoLapseFuel);

            var pending = new List<(string Abbr, ExecutiveOrderCommand Cmd)>();
            if (l.Orders) ExoPlan(g, s, minute, pending, l);
            foreach (var p in pending)
            {
                double[] before = ExoCost(eco, s.Find(p.Cmd.OrderId));
                g.Enqueue(p.Cmd);
                if (p.Cmd.Action == ExecutiveAction.Issue && s.StatusOf(s.Find(p.Cmd.OrderId)) == ExecutiveStatus.Ready && !l.Issued.ContainsKey(p.Abbr)) l.Issued[p.Abbr] = p.Cmd;
                l.Charged.Add((p.Cmd, before));
            }

            ProductionLine press = lines.Lines.FirstOrDefault();
            long cycles = press != null ? press.CyclesCompleted : 0;
            double wear = press != null ? press.Wear : 0;
            double fired = ammo.Calibers.Sum(k => (double)k.Fired);
            ResearchMinute(g, minute, l.Drive, tps, false);
            long now = s.Now;
            if (l.ConstitutedLogs < 0 && s.Started) l.ConstitutedLogs = ExoCount(g, "GABINETE DEL MANDO CONSTITUIDO");
            l.Minutes++;

            // Resultado de lo cursado este minuto.
            foreach (var p in pending)
            {
                ExecutiveOrderCommand cmd = p.Cmd;
                ExecutiveOrder o = s.Find(cmd.OrderId);
                l.Results.Add("MIN " + now + " · " + (cmd.Action == ExecutiveAction.Revoke ? "REVOCAR " : "CURSAR ") + p.Abbr + ": "
                              + (cmd.Action == ExecutiveAction.Revoke && cmd.Result == ExecutiveResult.Ok ? "REVOCADA"
                                  : cmd.Result != ExecutiveResult.Ok && cmd.Detail.Length > 0 ? "DENEGADA, " + cmd.Detail : ExecutiveOrderCommand.Describe(cmd.Result)));
                if (cmd.Action == ExecutiveAction.Issue && cmd.Result == ExecutiveResult.NoSlot)
                {
                    if (s.Slots == 2 && l.SlotDenied == null) l.SlotDenied = cmd;
                    if (s.Slots == 3 && l.SlotDenied3 == null) l.SlotDenied3 = cmd;
                }

                if (cmd.Action == ExecutiveAction.Issue && cmd.Result == ExecutiveResult.Exclusive && l.Exclusive == null) l.Exclusive = cmd;
                if (cmd.Action == ExecutiveAction.Revoke && cmd.Result == ExecutiveResult.Ok)
                {
                    l.Revoke = cmd;
                    l.RevokedAt = now;
                    l.AfterRevoke = !o.Active && o.InAftermath && o.ReadyAt == o.IssuedAt + o.Minutes + s.CooldownMinutes(o) && o.Minutes == 360
                                    && o.AfterUntil == o.IssuedAt + o.Minutes + o.Definition.Aftermath
                                    && Math.Abs(g.Context.Modifiers.Apply(StatKeys.MoraleRear, 0) - o.Definition.AfterEffects.Where(e => e.Stat == StatKeys.MoraleRear).Sum(e => e.Value)
                                                - OtherRear(g, s, o)) < 1e-9;
                }

                if (cmd.Action == ExecutiveAction.Issue && cmd.Result == ExecutiveResult.Cooling)
                {
                    l.Probes++;
                    if (!cmd.Detail.StartsWith("EN ENFRIAMIENTO HASTA", StringComparison.Ordinal)) l.ProbeFaults++;
                }
                else if (cmd.Action == ExecutiveAction.Issue && cmd.Result != ExecutiveResult.Ok && s.StatusOf(o) == ExecutiveStatus.Cooldown && p.Abbr != "REC")
                {
                    l.ProbeFaults++;
                }

                if (cmd.Action == ExecutiveAction.Issue && cmd.Result == ExecutiveResult.Ok && p.Abbr == "REX" && o.Issued == 2) l.RexAgain = true;
                if (cmd.Action == ExecutiveAction.Issue && cmd.Result == ExecutiveResult.Ok && p.Abbr == "AMP" && minute == ExoLapse) l.LapseIssued = o.IssuedAt;
            }

            // Coste exacto de lo cursado (nada más mueve esos artículos en el minuto de la orden salvo el consumo, igual en CONTROL).
            if (control != null || l.Orders)
            {
                foreach (var ch in l.Charged)
                {
                    if (ch.Cmd.Action != ExecutiveAction.Issue || ch.Cmd.Result != ExecutiveResult.Ok) continue;
                    ExecutiveOrder o = s.Find(ch.Cmd.OrderId);
                    double[] after = ExoCost(eco, o);
                    l.CostChecked++;
                    for (int i = 0; i < o.Definition.Cost.Count; i++)
                    {
                        double paid = ch.Before[i] - after[i], want = o.Definition.Cost[i].Amount;
                        if (paid < want - 1e-6 || paid > want + 2)
                        {
                            l.CostFaults++;
                            l.CostNotes.Add(o.Abbr + " " + o.Definition.Cost[i].Item + " PAGADO " + paid.ToString("0.###", CultureInfo.InvariantCulture) + " DE " + want);
                        }
                    }
                }
            }

            l.Charged.Clear();

            // Plazas, grupos, medidas y transiciones de cada orden.
            if (s.ActiveCount > s.Slots) l.SlotFaults++;
            var groups = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (ExecutiveOrder o in s.Orders)
            {
                if (o.Active && o.Definition.Group.Length > 0)
                {
                    int n;
                    groups.TryGetValue(o.Definition.Group, out n);
                    groups[o.Definition.Group] = n + 1;
                }

                bool has = g.Context.Modifiers.HasSource(o.Source), after = g.Context.Modifiers.HasSource(o.AfterSource);
                if (has != o.Active || after != (o.InAftermath && o.Definition.AfterEffects.Count > 0)) l.MeasureFaults++;
                ExecutiveStatus st = s.StatusOf(o), last;
                if (!l.Last.TryGetValue(o.Id, out last)) last = st;
                if (last == ExecutiveStatus.Active && st != ExecutiveStatus.Active)
                {
                    l.Ended++;
                    if (o.LastEnd == ExecutiveEnd.Expired)
                    {
                        bool ok = o.Until == now && o.IssuedAt + o.Definition.Duration == now && o.ReadyAt == now + s.CooldownMinutes(o)
                                  && g.Log.FindLatestContaining("ORDEN EJECUTIVA " + o.Abbr + " CUMPLIDA").IsValid
                                  && (o.Definition.Aftermath == 0 || o.AfterUntil == now + o.Definition.Aftermath);
                        if (!ok) l.EndFaults++;
                    }
                    else if (o.LastEnd == ExecutiveEnd.Lapsed)
                    {
                        l.LapsedAt = now;
                        LogEntry e = g.Log.FindLatestContaining("ORDEN EJECUTIVA " + o.Abbr + " CADUCADA");
                        l.LapseText = e.IsValid ? e.Message : string.Empty;
                        l.AfterLapse = e.IsValid && e.Precedence == Precedence.Priority && o.InAftermath && o.ReadyAt == now + s.CooldownMinutes(o)
                                       && Math.Abs(g.Context.Modifiers.Apply(StatKeys.MoraleFront, 0) - o.Definition.AfterEffects.Where(x => x.Stat == StatKeys.MoraleFront).Sum(x => x.Value)
                                                   - OtherFront(g, s, o)) < 1e-9;
                    }
                }

                if (last == ExecutiveStatus.Cooldown && st == ExecutiveStatus.Ready)
                {
                    if (!g.Log.FindLatestContaining("ORDEN EJECUTIVA " + o.Title + " DISPONIBLE DE NUEVO").IsValid || o.ReadyAt >= 0) l.ReadyFaults++;
                }

                l.Last[o.Id] = st;
            }

            if (groups.Values.Any(n => n > 1)) l.GroupFaults++;

            // Efectos medidos frente a CONTROL en las ventanas de la jornada intensiva y del fuego libre.
            ExecutiveOrder jil = Exo(s, "JIL"), flb = Exo(s, "FLB");
            MoraleState morale = g.Context.Services.Get<MoraleState>();
            if (l.Orders && jil.Active)
            {
                if (l.JilFrom < 0) l.JilFrom = now;
                l.JilTo = now;
            }

            if (l.Orders && flb.Active)
            {
                if (l.FireFrom < 0) l.FireFrom = now;
                l.FireTo = now;
            }

            if (control != null)
            {
                ExoWindow.JilFrom = l.JilFrom;
                ExoWindow.JilTo = l.JilTo;
                ExoWindow.FireFrom = l.FireFrom;
                ExoWindow.FireTo = l.FireTo;
            }

            if (press != null && ExoIn(l, now, true))
            {
                l.JilMinutes++;
                l.JilCycles += press.CyclesCompleted - cycles;
                l.JilWear += Math.Max(0, press.Wear - wear);
                if (l.Orders && control != null)
                {
                    ProductionLine cp = control.Context.Services.Get<LineState>().Lines.FirstOrDefault();
                    if (cp == null || Math.Abs(press.SpeedFactor - cp.SpeedFactor * 1.2) > 1e-9) l.JilSpeedFaults++;
                }
            }

            if (ExoIn(l, now, false))
            {
                l.FireMinutes++;
                l.FireRounds += ammo.Calibers.Sum(k => (double)k.Fired) - fired;
                if (l.Orders && control != null)
                {
                    ModifierRegistry mine = g.Context.Modifiers, other = control.Context.Modifiers;
                    if (Math.Abs(mine.PercentOf(StatKeys.CombatAmmoUse) - other.PercentOf(StatKeys.CombatAmmoUse) - 0.40) > 1e-9
                        || Math.Abs(mine.PercentOf(StatKeys.CombatDamage) - other.PercentOf(StatKeys.CombatDamage) - 0.15) > 1e-9
                        || Math.Abs(ammo.AmmoUse - Math.Max(0.25, Math.Min(3, mine.Factor(StatKeys.CombatAmmoUse)))) > 1e-12) l.FireFaults++;
                }
            }

            if (l.Orders && jil.InAftermath && !jil.Active)
            {
                double rear = morale.RearOrders;
                if (double.IsNaN(l.ShiftRear))
                {
                    l.ShiftRear = rear - OtherRear(g, s, jil);
                    var parts = new List<MoraleFactor>();
                    morale.RearTargetNow(parts);
                    l.ShiftTerm = parts.Where(x => x.Name == MoraleState.OrdersTerm).Sum(x => x.Points);
                    l.ShiftAfterText = g.Log.FindLatestContaining("ORDEN EJECUTIVA JIL CUMPLIDA").Message ?? string.Empty;
                    if (Math.Abs(morale.FrontOrders - OtherFront(g, s, jil)) > 1e-9) l.MoraleFaults++;
                }
            }

            if (tabs && minute % 60 == 30)
            {
                ulong hash = g.ComputeStateHash();
                if (l.Refreshes == 0) l.Tab.Tabs.Refresh(null);
                l.Tab.Tabs.Select(CommandTab.Command);
                l.Tab.RefreshSlow(g, null, null);
                l.Refreshes++;
                if (hash != g.ComputeStateHash()) l.ReadOnlyBreaks++;
            }
        }

        /// <summary>Ventana de medida: los minutos en que la orden rige en la línea con órdenes (la de CONTROL mide los mismos).</summary>
        private static bool ExoIn(ExecutiveLedger l, long now, bool shift)
        {
            if (l.Orders) return shift ? l.JilTo == now : l.FireTo == now;

            long from = shift ? ExoWindow.JilFrom : ExoWindow.FireFrom, to = shift ? ExoWindow.JilTo : ExoWindow.FireTo;
            return from >= 0 && now >= from && now <= to;
        }

        /// <summary>Ventanas de la línea con órdenes, para medir lo mismo en CONTROL.</summary>
        private static class ExoWindow
        {
            public static long JilFrom = -1, JilTo = -1, FireFrom = -1, FireTo = -1;
        }

        /// <summary>Moral de retaguardia por órdenes de las demás (para aislar la secuela de una).</summary>
        private static double OtherRear(GameManager g, ExecutiveState s, ExecutiveOrder except) => OtherSide(g, s, except, StatKeys.MoraleRear);

        private static double OtherFront(GameManager g, ExecutiveState s, ExecutiveOrder except) => OtherSide(g, s, except, StatKeys.MoraleFront);

        private static double OtherSide(GameManager g, ExecutiveState s, ExecutiveOrder except, string stat)
        {
            double sum = 0;
            foreach (ExecutiveOrder o in s.Orders)
            {
                if (o == except) continue;
                if (o.Active) sum += o.Definition.Effects.Where(e => e.Stat == stat && e.Kind == ModifierKind.Add).Sum(e => e.Value);
                if (o.InAftermath) sum += o.Definition.AfterEffects.Where(e => e.Stat == stat && e.Kind == ModifierKind.Add).Sum(e => e.Value);
            }

            return sum;
        }

        private static double[] ExoCost(EconomyState eco, ExecutiveOrder o)
        {
            var r = new double[o.Definition.Cost.Count];
            for (int i = 0; i < r.Length; i++) r[i] = eco.Base.Get(o.Definition.Cost[i].Item);
            return r;
        }

        private static int ExoCount(GameManager g, string fragment)
        {
            int n = 0;
            for (int i = 0; i < g.Log.Count; i++)
            {
                string m = g.Log[i].Message;
                if (m != null && m.Contains(fragment)) n++;
            }

            return n;
        }

        /// <summary>
        /// Plan del mando, solo a partir del minuto y del estado (la gemela lo sigue igual): rancho y estudio al abrir y la
        /// alerta sin plaza; al cumplirse, jornada intensiva, reconexión excluida y fuego libre; oficina de enlace el día 2,
        /// convoyes, leva y fortificación con la alerta sin plaza; leva revocada a las 6 h; rancho de nuevo al terminar su
        /// enfriamiento; alerta sin combustible el día 4. Cada 6 h, intento de volver a cursar lo que está en enfriamiento.
        /// </summary>
        private static void ExoPlan(GameManager g, ExecutiveState s, int minute, List<(string, ExecutiveOrderCommand)> orders, ExecutiveLedger l)
        {
            ExecutiveOrder rex = Exo(s, "REX"), pet = Exo(s, "PET"), jil = Exo(s, "JIL");
            void Issue(string abbr) => orders.Add((abbr, new ExecutiveOrderCommand(Exo(s, abbr).Id, ExecutiveAction.Issue)));
            if (minute == 3)
            {
                Issue("REX");
                Issue("PET");
                Issue("AMP");
                return;
            }

            if (rex.Issued == 1 && !rex.Active && jil.Issued == 0)
            {
                Issue("JIL");
                Issue("REC");
                Issue("FLB");
                return;
            }

            if (minute == ExoUpgrade)
            {
                l.Cabinet = new PurchaseUpgradeCommand("upg.command.cabinet");
                g.Enqueue(l.Cabinet);
                return;
            }

            if (minute == ExoSecond)
            {
                Issue("PVC");
                Issue("LER");
                Issue("TFU");
                Issue("AMP");
                return;
            }

            if (minute == ExoRevoke)
            {
                orders.Add(("LER", new ExecutiveOrderCommand(Exo(s, "LER").Id, ExecutiveAction.Revoke)));
                return;
            }

            if (minute == ExoLapse)
            {
                Issue("AMP");
                return;
            }

            if (rex.Issued == 1 && s.StatusOf(rex) == ExecutiveStatus.Ready)
            {
                Issue("REX");
                return;
            }

            if (minute % 360 == 0)
            {
                foreach (ExecutiveOrder o in s.Orders)
                {
                    if (s.StatusOf(o) == ExecutiveStatus.Cooldown) Issue(o.Abbr);
                }
            }
        }
    }
}
