using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Personnel;
using Retaguardia.Presentation;
using Retaguardia.Progression.Incidents;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int IncRandomDays = 6;
        private const int IncBatteryDays = 5;
        private const int IncBatteryFirst = 60;
        private const int IncBatterySpacing = 300;
        private const int IncTopUp = 60;
        private const int IncTwinRandom = 2 * 1440 + 300;
        private const int IncTwinBattery = IncBatteryFirst + 3 * IncBatterySpacing + 20;

        private static readonly string[] IncStock = { "res.rations", "res.fuel", "res.parts", "res.scrap", "box.mortar", "box.9mm" };
        private static readonly double[] IncFloor = { 400, 300, 40, 600, 6, 12 };

        /// <summary>Cierre pendiente de comprobar: lo que había antes del minuto en que se cierra el incidente.</summary>
        private sealed class IncClosureProbe
        {
            public OpenIncident Incident;
            public int Option;
            public ResolveIncidentCommand Command;
            public readonly Dictionary<ItemId, double> Before = new Dictionary<ItemId, double>();
            public readonly Dictionary<ItemId, double> Free = new Dictionary<ItemId, double>();
            public int Injured, OnDuty;
        }

        /// <summary>Lo que se mide de una línea del escenario de incidentes.</summary>
        private sealed class IncidentLedger
        {
            public bool Orders, Battery, Tabs;
            public readonly CommandCenterModel Tab = new CommandCenterModel();
            public int ServiceLogs = -1, SuspendedLogs = -1;
            public readonly List<long> Onsets = new List<long>();
            public readonly Dictionary<string, List<long>> ByClass = new Dictionary<string, List<long>>(StringComparer.Ordinal);
            public int SeenOpened, MaxOpen, OnsetFaults, AuthFaults, ConditionFaults;
            public int DeadlineFaults, ReminderFaults, Closures, OrderedClosures, DefaultClosures;
            public int ConsequenceFaults, CostFaults, InjuryFaults, EffectFaults, SourceFaults, ExpireFaults, RiskFaults, Risky, RiskyOk;
            public int IndMinutes, LogMinutes, ThreatMinutes;
            public int FeverInjured = -1, FuelFireLost = -1;
            public double FuelLost, Recovered;
            public int Refreshes, ReadOnlyBreaks, PanelFaults;
            public readonly List<string> Notes = new List<string>();
            public readonly List<string> Closed = new List<string>();
            public readonly List<IncClosureProbe> Pending = new List<IncClosureProbe>();
            public readonly HashSet<int> Ordered = new HashSet<int>();
            public readonly Dictionary<int, long> EffectUntil = new Dictionary<int, long>();
            public readonly HashSet<int> LastOpen = new HashSet<int>();
        }

        /// <summary>
        /// 0.0.66: incidentes tácticos aleatorios. Dos líneas con el sorteo real del Centro de Operaciones Tácticas durante
        /// seis días con la misma semilla y el mismo abasto diario: MANDO ordena la primera opción que Base Central cubre en
        /// el minuto siguiente a cada parte y SIN ÓRDENES deja vencer cada plazo. Dos líneas con los incidentes aleatorios
        /// suspendidos y una batería con las once clases abiertas por guion cada 5 h: BATERÍA ordena la primera opción y
        /// BATERÍA SIN ÓRDENES deja vencer el plazo. Comprueba la calma, la separación, el tope de abiertos y el enfriamiento
        /// de cada clase, el aviso y el cierre a su plazo, el coste, el riesgo, cada consecuencia en Base Central, en
        /// enfermería y en el registro de modificadores, la caducidad de los efectos, la ventaja de ordenar frente a no
        /// hacerlo, dos gemelas, la pestaña MANDO y el coste.
        /// </summary>
        private static void Incidents(Report report, ulong seed)
        {
            GameManager a = Program.CreateGameUnstarted(new GameConfig { Seed = seed });
            GameManager c = Program.CreateGameUnstarted(new GameConfig { Seed = seed });
            GameManager b = Program.CreateGame(seed);
            GameManager d = Program.CreateGame(seed);
            a.Start();
            c.Start();
            b.Start();
            d.Start();
            int tps = a.Config.TicksPerSecond;
            var la = new IncidentLedger { Orders = true };
            var lc = new IncidentLedger();
            var lb = new IncidentLedger { Orders = true, Battery = true };
            var ld = new IncidentLedger { Battery = true, Tabs = true };
            var lwa = new IncidentLedger { Orders = true };
            var lwd = new IncidentLedger { Battery = true };
            GameManager twinA = null, twinD = null;
            bool twinALoaded = false, twinDLoaded = false;
            string twinAState = string.Empty, twinDState = string.Empty;
            int days = Math.Max(IncRandomDays, IncBatteryDays);
            for (int minute = 1; minute <= days * 1440; minute++)
            {
                if (minute <= IncRandomDays * 1440)
                {
                    IncMinute(a, minute, la, tps);
                    IncMinute(c, minute, lc, tps);
                    if (twinA != null) IncMinute(twinA, minute, lwa, tps);
                }

                if (minute <= IncBatteryDays * 1440)
                {
                    IncMinute(b, minute, lb, tps);
                    IncMinute(d, minute, ld, tps);
                    if (twinD != null) IncMinute(twinD, minute, lwd, tps);
                }

                if (minute == IncTwinRandom) twinA = IncTwin(a, out twinALoaded, out twinAState);
                if (minute == IncTwinBattery) twinD = IncTwin(d, out twinDLoaded, out twinDState);
            }

            bool twinAEnd = twinA != null && twinA.ComputeStateHash() == a.ComputeStateHash();
            bool twinDEnd = twinD != null && twinD.ComputeStateHash() == d.ComputeStateHash();
            twinA?.Dispose();
            twinD?.Dispose();

            IncidentState sa = a.Context.Services.Get<IncidentState>(), sc = c.Context.Services.Get<IncidentState>();
            IncidentState sb = b.Context.Services.Get<IncidentState>(), sd = d.Context.Services.Get<IncidentState>();
            Line("CENTRO DE OPERACIONES TÁCTICAS: " + sa.Records.Count + " CLASES · CALMA " + sa.Board.Quiet + " H · MEDIA " + sa.Board.Mean.ToString("0.#", CultureInfo.InvariantCulture)
                 + " H · SEPARACIÓN " + sa.Board.Gap + " H · HASTA " + sa.Board.MaxOpen + " ABIERTOS");
            foreach ((string name, IncidentState s, IncidentLedger l) in new[] { ("MANDO", sa, la), ("SIN ÓRDENES", sc, lc), ("BATERÍA", sb, lb), ("BATERÍA SIN ÓRDENES", sd, ld) })
            {
                Line(name + ": ABIERTOS " + s.TotalOpened + " · POR ORDEN " + s.TotalOrdered + " · SIN ORDEN " + s.TotalDefaulted + " · CON RIESGO " + l.Risky + " (ÉXITO " + l.RiskyOk + ", FRACASO "
                     + (l.Risky - l.RiskyOk) + ") · A ENFERMERÍA " + s.TotalInjured + " · COMBUSTIBLE PERDIDO " + F(l.FuelLost) + " L · RECUPERADO " + F(l.Recovered)
                     + " · MIN CON CADENCIA MERMADA " + l.IndMinutes + " · MIN CON CONVOYES FRENADOS " + l.LogMinutes + " · MIN CON MÁS PRESIÓN " + l.ThreatMinutes);
            }

            Line("APERTURAS DE MANDO: " + string.Join(", ", la.Onsets.Select(m => IncidentState.When(m))));
            Line("APERTURAS SIN ÓRDENES: " + string.Join(", ", lc.Onsets.Select(m => IncidentState.When(m))));
            foreach (string s in la.Closed.Take(4)) Line("   " + s);
            foreach (string s in ld.Closed.Take(3)) Line("   " + s);
            Line("FIEBRE: BATERÍA " + lb.FeverInjured + " HOMBRES A ENFERMERÍA · SIN ÓRDENES " + ld.FeverInjured + " · INCENDIO: BATERÍA " + lb.FuelFireLost + " L PERDIDOS · SIN ÓRDENES " + ld.FuelFireLost + " L");
            Line("GEMELA DE MANDO GUARDADA EN EL MIN " + IncTwinRandom + ": " + twinAState);
            Line("GEMELA DE BATERÍA SIN ÓRDENES GUARDADA EN EL MIN " + IncTwinBattery + ": " + twinDState);
            if (la.Notes.Count + lb.Notes.Count + lc.Notes.Count + ld.Notes.Count > 0)
                Line("INCIDENCIAS: " + string.Join(" | ", la.Notes.Concat(lb.Notes).Concat(lc.Notes).Concat(ld.Notes).Take(6)));
            IncidentModel m = ld.Tab.Incidents;
            Line("PESTAÑA MANDO: " + m.HeaderText + " · " + m.CadenceText + " · " + m.TotalsText);

            report.Check("CENTRO: un solo parte de servicio en el primer minuto de cada línea; con los incidentes suspendidos no se sortea ninguno y solo se abren los del guion",
                la.ServiceLogs == 1 && lc.ServiceLogs == 1 && lb.SuspendedLogs == 1 && ld.SuspendedLogs == 1 && !sa.Suspended && sb.Suspended && sd.Suspended
                && sb.TotalOpened == sb.Records.Count && sd.TotalOpened == sd.Records.Count);
            report.Check("CADENCIA: tras las 12 h de calma, a la hora en punto, con 6 h de separación, nunca más de dos abiertos y cada clase fuera de su enfriamiento, autorizada y con su condición",
                la.Onsets.Count >= 4 && lc.Onsets.Count >= 4 && la.OnsetFaults == 0 && lc.OnsetFaults == 0 && la.AuthFaults + lc.AuthFaults == 0
                && la.ConditionFaults + lc.ConditionFaults == 0 && la.MaxOpen <= 2 && lc.MaxOpen <= 2);
            report.Check("PLAZO: sin orden del mando cada incidente se cierra en su minuto con la opción prevista, tras el aviso de los últimos 30 minutos",
                lc.DefaultClosures == sc.TotalDefaulted && sc.TotalDefaulted > 0 && ld.DefaultClosures == sd.Records.Count && lc.DeadlineFaults + ld.DeadlineFaults == 0
                && lc.ReminderFaults + ld.ReminderFaults == 0 && sc.TotalOrdered == 0 && sd.TotalOrdered == 0);
            report.Check("ORDEN: el mando resuelve cada incidente en el minuto siguiente al parte con la opción elegida y su coste exacto",
                la.OrderedClosures == sa.TotalOrdered && sa.TotalOrdered > 0 && lb.OrderedClosures == sb.Records.Count && la.CostFaults + lb.CostFaults == 0
                && sa.TotalDefaulted == 0 && sb.TotalDefaulted == 0);
            report.Check("RIESGO: cada opción con riesgo tira su probabilidad una vez y las demás salen siempre bien",
                la.RiskFaults + lb.RiskFaults == 0 && la.Risky + lb.Risky > 0 && sa.TotalSucceeded + sa.TotalFailed == la.Risky && sb.TotalSucceeded + sb.TotalFailed == lb.Risky);
            report.Check("CONSECUENCIAS: material recuperado, partes perdidas de las existencias y hombres a enfermería en el acto en cada cierre",
                la.Closures + lb.Closures + lc.Closures + ld.Closures > 0 && la.ConsequenceFaults + lb.ConsequenceFaults + lc.ConsequenceFaults + ld.ConsequenceFaults == 0
                && la.InjuryFaults + lb.InjuryFaults + lc.InjuryFaults + ld.InjuryFaults == 0);
            report.Check("EFECTOS: cada minuto rige la fuente de cada efecto en vigor y ninguna otra; cada efecto cesa en su minuto",
                la.EffectFaults + lb.EffectFaults + lc.EffectFaults + ld.EffectFaults == 0 && la.SourceFaults + lb.SourceFaults + lc.SourceFaults + ld.SourceFaults == 0
                && la.ExpireFaults + lb.ExpireFaults + lc.ExpireFaults + ld.ExpireFaults == 0 && ld.IndMinutes > 0);
            report.Check("MANDO: con órdenes menos cadencia mermada, convoyes frenados y presión sobre el perímetro, menos enfermos en la fiebre y menos combustible perdido en el incendio",
                lb.IndMinutes < ld.IndMinutes && lb.LogMinutes < ld.LogMinutes && lb.ThreatMinutes < ld.ThreatMinutes && lb.FeverInjured >= 0 && lb.FeverInjured < ld.FeverInjured
                && lb.FuelFireLost >= 0 && lb.FuelFireLost < ld.FuelFireLost);
            report.Check("INCIDENTES: gemelas guardadas con sorteo en curso y con un incidente abierto y efectos en vigor, idénticas hasta el final",
                twinALoaded && twinAEnd && twinDLoaded && twinDEnd);
            report.Check("PESTAÑA MANDO: incidentes abiertos, opciones, efectos y diario sin alterar la partida",
                ld.Refreshes > 0 && ld.ReadOnlyBreaks == 0 && ld.PanelFaults == 0 && m.Visible && m.Journal.Count > 0);

            // Coste: seis horas más de MANDO con incidentes en curso.
            long measured = 6L * 60 * tps;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            a.Step(measured);
            watch.Stop();
            double us = watch.Elapsed.TotalMilliseconds * 1000.0 / measured, perCycle = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            var model = new IncidentModel();
            var refresh = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++)
            {
                model.Refresh(d);
                model.Feedback = i.ToString(CultureInfo.InvariantCulture);
            }

            refresh.Stop();
            double ms = refresh.Elapsed.TotalMilliseconds / 20;
            Line("COSTE CON EL CENTRO DE OPERACIONES TÁCTICAS: " + us.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + perCycle.ToString("0.0", CultureInfo.InvariantCulture)
                 + " B/CICLO · REFRESCO DEL PANEL " + ms.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
            report.Check("INCIDENTES: coste estable (< 45 µs y < 128 B por ciclo; panel < 10 ms)", us < 45 && perCycle < 128 && ms < 10);
            a.Dispose();
            b.Dispose();
            c.Dispose();
            d.Dispose();
        }

        private static GameManager IncTwin(GameManager g, out bool loaded, out string state)
        {
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            saves.Save(g, SaveReason.Manual);
            LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), g.Config);
            GameManager twin = load.Game;
            IncidentState ts = twin != null ? twin.Context.Services.Get<IncidentState>() : null;
            loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0 && ts != null && twin.ComputeStateHash() == g.ComputeStateHash();
            state = ts != null
                ? ts.Open.Count + " ABIERTOS" + (ts.Open.Count > 0 ? " (" + string.Join(", ", ts.Open.Select(o => o.Code)) + ")" : string.Empty) + " · " + ts.Effects.Count
                  + " EFECTOS EN VIGOR · " + ts.TotalOpened + " ABIERTOS EN TOTAL · INCIDENTES ALEATORIOS " + (ts.Suspended ? "SUSPENDIDOS" : "EN SERVICIO")
                : "CARGA " + load.Status;
            return twin;
        }

        /// <summary>Un minuto del escenario de incidentes: abasto, guion, órdenes del mando y comprobaciones.</summary>
        private static void IncMinute(GameManager g, int minute, IncidentLedger l, int tps)
        {
            IncidentState s = g.Context.Services.Get<IncidentState>();
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            RearPersonnelState rear = g.Context.Services.Get<RearPersonnelState>();
            ModifierRegistry mods = g.Context.Modifiers;
            if (minute == 1)
            {
                UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently("unl.lines.press");
                unlocks.GrantSilently("unl.routes");
                unlocks.GrantSilently("unl.tab.front");
            }

            // Abasto igual en todas las líneas, cada día a la misma hora.
            if (minute % 1440 == IncTopUp || minute == 1)
            {
                for (int i = 0; i < IncStock.Length; i++)
                {
                    ItemId item = eco.Catalog.Require(IncStock[i]);
                    if (eco.Base.Get(item) < IncFloor[i]) eco.Base.SetAmount(item, IncFloor[i]);
                }
            }

            // Guion de la batería: una clase cada 5 h.
            if (l.Battery && minute >= IncBatteryFirst && (minute - IncBatteryFirst) % IncBatterySpacing == 0)
            {
                int k = (minute - IncBatteryFirst) / IncBatterySpacing;
                if (k < s.Records.Count) g.Enqueue(new RaiseIncidentCommand(s.Records[k].Definition.Id));
            }

            // Órdenes del mando: la primera opción que Base Central cubre; si ninguna, la prevista.
            if (l.Orders)
            {
                foreach (OpenIncident inc in s.Open)
                {
                    if (l.Ordered.Contains(inc.Serial)) continue;
                    string why;
                    int option = s.CanChoose(inc, 0, out why) == IncidentResult.Ok ? 0 : inc.Definition.Default;
                    var cmd = new ResolveIncidentCommand(inc.Serial, option);
                    g.Enqueue(cmd);
                    l.Ordered.Add(inc.Serial);
                    l.Pending.Add(IncProbe(s, eco, rear, inc, option, cmd));
                }
            }

            // Cierres por plazo de este minuto.
            foreach (OpenIncident inc in s.Open)
            {
                if (l.Ordered.Contains(inc.Serial) || inc.Deadline != s.Now + 1) continue;
                l.Pending.Add(IncProbe(s, eco, rear, inc, inc.Definition.Default, null));
            }

            ulong hash = 0;
            bool tab = l.Tabs && minute % 60 == 30;
            g.Step(tps);
            long now = s.Now;

            if (l.ServiceLogs < 0)
            {
                l.ServiceLogs = CountLog(g, IncidentState.Callsign + " EN SERVICIO: 11 CLASES");
                l.SuspendedLogs = CountLog(g, "INCIDENTES ALEATORIOS SUSPENDIDOS POR LA CONFIGURACIÓN");
            }

            // Aperturas.
            l.MaxOpen = Math.Max(l.MaxOpen, s.Open.Count);
            if (s.TotalOpened > l.SeenOpened)
            {
                if (s.TotalOpened - l.SeenOpened > 1) l.OnsetFaults++;
                l.SeenOpened = s.TotalOpened;
                OpenIncident o = s.Open.LastOrDefault();
                if (o != null && !l.Battery)
                {
                    IncidentDefinition def = o.Definition;
                    l.Onsets.Add(o.OpenedAt);
                    if (o.OpenedAt % 60 != 0 || o.OpenedAt < s.QuietUntil) l.OnsetFaults++;
                    if (l.Onsets.Count > 1 && o.OpenedAt - l.Onsets[l.Onsets.Count - 2] < s.Board.Gap * 60L) l.OnsetFaults++;
                    List<long> times;
                    if (!l.ByClass.TryGetValue(def.Id, out times)) l.ByClass[def.Id] = times = new List<long>();
                    if (times.Count > 0 && o.OpenedAt - times[times.Count - 1] < def.Cooldown * 60L) l.OnsetFaults++;
                    times.Add(o.OpenedAt);
                    if (!s.Authorized(def)) l.AuthFaults++;
                    if (def.RequireItem.Length > 0 && eco.Base.Get(eco.Catalog.Require(def.RequireItem)) + 50 < def.RequireAmount) l.ConditionFaults++;
                }
            }

            // Aviso: cada incidente abierto lleva el aviso exactamente en sus últimos 30 minutos.
            foreach (OpenIncident inc in s.Open)
            {
                if (inc.Reminded != (inc.Deadline - now <= IncidentState.ReminderMinutes) && !l.Ordered.Contains(inc.Serial)) l.ReminderFaults++;
                if (now >= inc.Deadline) l.DeadlineFaults++;
            }

            // Cierres comprobados.
            for (int i = l.Pending.Count - 1; i >= 0; i--)
            {
                IncClosureProbe p = l.Pending[i];
                if (s.FindOpen(p.Incident.Serial) != null)
                {
                    if (p.Command == null) l.DeadlineFaults++;
                    else l.ConsequenceFaults++;
                    l.Pending.RemoveAt(i);
                    continue;
                }

                IncCheck(g, s, eco, l, p, now);
                l.Pending.RemoveAt(i);
            }

            // Cierres que nadie esperaba (ni por orden ni por plazo).
            foreach (int serial in l.LastOpen)
            {
                if (s.FindOpen(serial) == null && !l.Ordered.Contains(serial) && !l.Closed.Any(x => x.StartsWith("#" + serial + " ", StringComparison.Ordinal))) l.DeadlineFaults++;
            }

            l.LastOpen.Clear();
            foreach (OpenIncident inc in s.Open) l.LastOpen.Add(inc.Serial);

            // Efectos en vigor: su fuente y ninguna otra; cada uno cesa en su minuto.
            var current = new HashSet<int>();
            foreach (IncidentEffect e in s.Effects)
            {
                current.Add(e.Serial);
                if (!mods.HasSource(e.Source) || now >= e.Until) l.EffectFaults++;
                if (!l.EffectUntil.ContainsKey(e.Serial)) l.EffectUntil[e.Serial] = e.Until;
                foreach (StatModifier sm in e.Outcome.Effects)
                {
                    if (sm.Stat == StatKeys.IndustrySpeed && sm.Value < 0) l.IndMinutes++;
                    if (sm.Stat == StatKeys.LogisticsSpeed && sm.Value < 0) l.LogMinutes++;
                    if (sm.Stat == StatKeys.CombatThreat && sm.Value > 0) l.ThreatMinutes++;
                }
            }

            foreach (int serial in l.EffectUntil.Keys.ToList())
            {
                if (current.Contains(serial)) continue;
                if (l.EffectUntil[serial] != now) l.ExpireFaults++;
                l.EffectUntil.Remove(serial);
            }

            for (int serial = 1; serial < s.NextSerial; serial++)
            {
                if (!current.Contains(serial) && mods.HasSource(IncidentState.SourcePrefix + serial.ToString(CultureInfo.InvariantCulture))) l.SourceFaults++;
            }

            // Pestaña MANDO a cada media hora: solo lee y muestra cada incidente abierto con sus opciones.
            if (tab)
            {
                hash = g.ComputeStateHash();
                l.Tab.Tabs.Refresh(null);
                l.Tab.Tabs.Select(CommandTab.Command);
                l.Tab.RefreshSlow(g, null, null);
                l.Refreshes++;
                if (g.ComputeStateHash() != hash) l.ReadOnlyBreaks++;
                IncidentModel im = l.Tab.Incidents;
                if (im.Rows.Count != s.Open.Count || im.Effects.Count != s.Effects.Count) l.PanelFaults++;
                for (int i = 0; i < im.Rows.Count; i++)
                {
                    IncidentRow r = im.Rows[i];
                    OpenIncident o = s.Open[i];
                    if (r.Serial != o.Serial || r.Options.Count != o.Definition.Options.Count || r.Urgent != (o.Deadline - now <= IncidentState.ReminderMinutes)
                        || r.Options.Count(x => x.IsDefault) != 1) l.PanelFaults++;
                }
            }
        }

        private static IncClosureProbe IncProbe(IncidentState s, EconomyState eco, RearPersonnelState rear, OpenIncident inc, int option, ResolveIncidentCommand cmd)
        {
            var p = new IncClosureProbe { Incident = inc, Option = option, Command = cmd, Injured = s.TotalInjured };
            p.OnDuty = rear != null ? rear.Staff.Count(m => m.OnDuty(s.Now)) : 0;
            IncidentOption o = inc.Definition.Options[option];
            var items = new List<ItemId>();
            for (int i = 0; i < o.Cost.Count; i++) items.Add(o.Cost[i].Item);
            foreach (IncidentOutcome oc in new[] { o.Success, o.Failure })
            {
                if (oc == null) continue;
                for (int i = 0; i < oc.Gain.Count; i++) items.Add(oc.Gain[i].Item);
                for (int i = 0; i < oc.Losses.Count; i++) items.Add(oc.Losses[i].Item);
            }

            foreach (ItemId id in items)
            {
                p.Before[id] = eco.Base.Get(id);
                p.Free[id] = eco.Base.Free(id);
            }

            return p;
        }

        /// <summary>Comprueba un cierre: coste, riesgo, existencias, enfermería, efectos y diario.</summary>
        private static void IncCheck(GameManager g, IncidentState s, EconomyState eco, IncidentLedger l, IncClosureProbe p, long now)
        {
            IncidentDefinition def = p.Incident.Definition;
            IncidentOption opt = def.Options[p.Option];
            bool ordered = p.Command != null;
            bool success = ordered ? p.Command.Success : true;
            l.Closures++;
            if (ordered)
            {
                l.OrderedClosures++;
                if (p.Command.Result != IncidentResult.Ok)
                {
                    l.CostFaults++;
                    l.Notes.Add(p.Incident.Code + " " + p.Command.Result + " " + p.Command.Detail);
                    return;
                }
            }
            else
            {
                l.DefaultClosures++;
                if (now != p.Incident.Deadline) l.DeadlineFaults++;
            }

            if (opt.Risky)
            {
                l.Risky++;
                if (success) l.RiskyOk++;
            }
            else if (!success) l.RiskFaults++;

            IncidentOutcome outcome = success ? opt.Success : opt.Failure;
            IncidentEntry entry = s.Journal.FirstOrDefault(e => e.Text.StartsWith("INCIDENTE " + p.Incident.Code + " ", StringComparison.Ordinal));
            if (entry == null || !entry.Text.Contains(opt.Label) || !entry.Text.Contains(outcome.Text) || entry.Minute != (ordered ? now - 1 : now) && entry.Minute != now)
            {
                l.ConsequenceFaults++;
                l.Notes.Add(p.Incident.Code + " SIN ASIENTO DE CIERRE");
                return;
            }

            l.Closed.Add("#" + p.Incident.Serial + " " + entry.Text);
            long closed = entry.Minute;

            // Existencias: coste, material recuperado (lo que cabe) y la parte perdida, con el consumo del minuto de margen.
            foreach (KeyValuePair<ItemId, double> kv in p.Before)
            {
                ItemId id = kv.Key;
                double x = kv.Value, free = p.Free[id];
                if (ordered)
                {
                    for (int i = 0; i < opt.Cost.Count; i++)
                    {
                        if (opt.Cost[i].Item != id) continue;
                        x -= opt.Cost[i].Amount;
                        free += opt.Cost[i].Amount;
                    }
                }

                for (int i = 0; i < outcome.Gain.Count; i++)
                {
                    if (outcome.Gain[i].Item != id) continue;
                    double got = Math.Min(outcome.Gain[i].Amount, free);
                    x += got;
                    l.Recovered += got;
                }

                for (int i = 0; i < outcome.Losses.Count; i++)
                {
                    if (outcome.Losses[i].Item != id) continue;
                    double lost = Math.Floor(x * outcome.Losses[i].Share + 1e-9);
                    x -= lost;
                    if (eco.Catalog[id].Id == "res.fuel")
                    {
                        l.FuelLost += lost;
                        if (def.Id == "inc.fuelfire") l.FuelFireLost = (int)lost;
                    }
                }

                double have = eco.Base.Get(id);
                if (Math.Abs(have - x) > 3 + 0.01 * Math.Abs(x))
                {
                    if (ordered && opt.Cost.Count > 0 && Enumerable.Range(0, opt.Cost.Count).Any(i => opt.Cost[i].Item == id)) l.CostFaults++;
                    else l.ConsequenceFaults++;
                    l.Notes.Add(p.Incident.Code + " " + eco.Catalog[id].Id + " " + F(have) + " DE " + F(x));
                }
            }

            // Enfermería.
            int injured = s.TotalInjured - p.Injured;
            if (injured != Math.Min(outcome.Injured, p.OnDuty))
            {
                l.InjuryFaults++;
                l.Notes.Add(p.Incident.Code + " ENFERMERÍA " + injured + " DE " + outcome.Injured);
            }

            if (def.Id == "inc.fever") l.FeverInjured = injured;
            if (def.Id == "inc.fuelfire" && l.FuelFireLost < 0) l.FuelFireLost = 0;

            // Efectos.
            IncidentEffect effect = s.Effects.FirstOrDefault(e => e.Serial == p.Incident.Serial);
            if (outcome.Effects.Count > 0)
            {
                if (effect == null || effect.Until != closed + outcome.Hours * 60L || !g.Context.Modifiers.HasSource(effect.Source)) l.EffectFaults++;
            }
            else if (effect != null) l.EffectFaults++;
        }
    }
}
