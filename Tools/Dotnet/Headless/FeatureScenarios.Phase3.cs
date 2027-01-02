using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Systems;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Chain;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Orders;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Repair;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int Phase3Days = 12;

        /// <summary>Lo que se mide de cada campaña de la fase 3 mientras corre.</summary>
        private sealed class Phase3Ledger
        {
            public int Audits;
            public int ReadinessFaults;
            public int DryAudits;
            public double MinDays = double.PositiveInfinity;
            public string MinDaysAt = string.Empty;
            public int SuspendedId;
            public int DeletedId;
            public bool SuspendedStays = true;
            public int ImmediateDay = -1;
            public long ImmediateMinute = -1;
            public int UnlockMinute = -1;
            public bool TankerOrdered;
            public bool TakeoverPending;
            public bool VetoedBeforeTakeover;
            public int CommanderId;
            public int CycleItems;
            public bool FuelFault;
            public bool FuelDelivered;
            public double Requisitioned;
            public double Surplus;
            public double Remitted;
            public double RemittedLiters;
            public int RequisitionEnd;
            public bool OrdersSet;
            public int HandoverMinute = -1;
            public string DeletedKey = string.Empty;
            public readonly Dictionary<int, double[]> Start = new Dictionary<int, double[]>();
        }

        /// <summary>
        /// 0.0.40, cierre de la fase 3: ciclo completo Base → Fábrica → Paletización → Convoy →
        /// Sector en tiempo real. Tres campañas de doce días desde cero con la misma semilla y
        /// amenaza ×2: la industria la levanta el operador de la fase 2 (con la dirección de
        /// producción delegada) y el muelle paletiza lo que sale de las líneas. El Alto Mando requisa
        /// cajas hasta que se autoriza la red de rutas; después retira el excedente y completa con una
        /// remesa lo que no alcanza el día y medio de consumo. El combustible de los puestos corre a
        /// su cargo hasta el gasóleo propio y desde entonces sale de Base Central en la primera
        /// cisterna. Hasta las órdenes permanentes, el mando despacha convoyes rápidos. La columna
        /// JEFATURA delega sostenimiento, protección y medios en la Jefatura de Logística sin dar una
        /// sola orden de ruta; un día después el mando suspende una de sus órdenes, da de baja otra y
        /// registra la de relevo del puesto vetado. La columna MANDO registra las doce órdenes
        /// permanentes de 0.0.33 y no vuelve a tocarlas. La gemela sigue a la JEFATURA y se guarda y
        /// carga en el día 9. Audita cada 10 min el estado logístico frente a los puestos; al cierre
        /// comprueba la conservación de cada artículo a lo largo de la cadena, los partes diarios
        /// frente a los acumulados, el servicio a los puestos y el coste.
        /// </summary>
        private static void Phase3Campaign(Report report, ulong seed)
        {
            GameManager staffed = Program.CreateGame(seed);
            staffed.Start();
            GameManager manual = Program.CreateGame(seed);
            manual.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            var threat = new[] { new StatModifier(StatKeys.LogisticsRisk, ModifierKind.Percent, 1.0) };
            var ops = new Dictionary<GameManager, IndustryOperator> { [staffed] = Phase2Operator(true), [manual] = Phase2Operator(true), [twin] = Phase2Operator(true) };
            var delegated = new Dictionary<GameManager, bool> { [staffed] = true, [manual] = false, [twin] = true };
            var ledgers = new Dictionary<GameManager, Phase3Ledger> { [staffed] = new Phase3Ledger(), [manual] = new Phase3Ledger(), [twin] = new Phase3Ledger() };
            foreach (GameManager g in new[] { staffed, manual, twin })
            {
                g.Context.Modifiers.SetSource("scenario.threat", threat);
                g.Step(1);
            }
            int tps = staffed.Config.TicksPerSecond;
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;

            for (int minute = 1; minute <= Phase3Days * 1440; minute++)
            {
                foreach (GameManager g in new[] { staffed, manual, twin })
                {
                    ops[g].Decide(g);
                    Phase3Logistics(g, minute, delegated[g], ledgers[g]);

                    // Requisa horaria del Alto Mando hasta que entra en servicio el centro de convoyes: desde entonces todo sale por convoy.
                    if (minute % 60 == 0)
                    {
                        if (!RouteNetworkSystem.IsUnlocked(g.Context))
                        {
                            ledgers[g].Requisitioned += Requisition(g);
                            ledgers[g].RequisitionEnd = minute;
                        }
                        else
                        {
                            Phase3Balance(g, ledgers[g]);
                        }
                    }
                }

                staffed.Step(tps);
                manual.Step(tps);
                twin.Step(tps);
                foreach (GameManager g in new[] { staffed, manual }) Phase3Audit(g, minute, ledgers[g]);
                if (ledgers[manual].UnlockMinute < 0 && LogisticsStaffSystem.IsUnlocked(manual.Context)) ledgers[manual].UnlockMinute = minute;

                if (!reloaded && minute == 8 * 1440 + 200)
                {
                    reloaded = true;
                    reloadMinute = minute;
                    SupplyChainState chain = twin.Context.Services.Get<SupplyChainState>();
                    LogisticsStaffState staff = twin.Context.Services.Get<LogisticsStaffState>();
                    reloadState = "CADENA " + SupplyChainState.Label(chain.Readiness) + " · " + chain.Reports.Count + " PARTES · JEFATURA " + staff.TotalOrders + " ALTAS, "
                        + staff.TotalAdjustments + " AJUSTES, " + staff.Vetoed.Count + " VETOS";
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg =>
                    {
                        GameManager fresh = Program.CreateGameUnstarted(cfg);
                        fresh.Context.Modifiers.SetSource("scenario.threat", threat);
                        fresh.Context.Modifiers.SetSource("scenario.calm", new[] { new StatModifier(StatKeys.OutpostUpkeep, ModifierKind.Percent, -0.5) });
                        return fresh;
                    }, twin.Config);
                    bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                    reloadMatches = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (loaded ? " · " + HashDiff(load.Game, twin) : string.Empty);
                    if (load.Game != null)
                    {
                        IndustryOperator twinOps = ops[twin];
                        Phase3Ledger twinLedger = ledgers[twin];
                        twin.Dispose();
                        twin = load.Game;
                        ops[twin] = twinOps;
                        delegated[twin] = true;
                        ledgers[twin] = twinLedger;
                    }
                }
            }

            GameCatalog catalog = staffed.Context.Services.Get<GameCatalog>();
            foreach (GameManager g in new[] { staffed, manual })
            {
                Phase3Ledger l = ledgers[g];
                Line((g == staffed ? "JEFATURA" : "MANDO") + ": REQUISA DEL ALTO MANDO HASTA EL MIN " + l.RequisitionEnd + " (" + F(l.Requisitioned) + " CAJAS), DESPUÉS EXCEDENTE " + F(l.Surplus) + " CAJAS Y REMESA " + F(l.Remitted) + " CAJAS, " + F(l.RemittedLiters) + " L · CENTRO DE CONVOYES EN SERVICIO, "
                    + (g == staffed ? "JEFATURA DELEGADA" : "ÓRDENES PERMANENTES") + " EN EL MIN " + l.HandoverMinute);
            }

            var results = new Dictionary<GameManager, string>();
            bool cycle = true, conservation = true, dailies = true, readiness = true;
            foreach (GameManager g in new[] { staffed, manual })
            {
                string name = g == staffed ? "JEFATURA" : "MANDO";
                SupplyChainState chain = g.Context.Services.Get<SupplyChainState>();
                OutpostState outposts = g.Context.Services.Get<OutpostState>();
                ConvoyState convoys = g.Context.Services.Get<ConvoyState>();
                Phase3Ledger l = ledgers[g];
                double consumed = 0, unmet = 0;
                Line(name + ": CADENA " + chain.Minute + " MIN · ESTADO " + SupplyChainState.Label(chain.Readiness) + " (" + chain.ReadinessText + ") · VERDE "
                    + Pct(chain.GreenShare) + " · ÁMBAR " + Pct(Share(chain.AmberMinutes, chain)) + " · ROJO " + Pct(Share(chain.RedMinutes, chain)) + " · "
                    + convoys.TotalCompleted + " CONVOYES · " + convoys.TotalAmbushes + " EMBOSCADAS · " + F(convoys.TotalKg / 1000) + " T ENTREGADAS · "
                    + F(convoys.TotalLostKg) + " KG PERDIDOS · DÍAS SIN ABASTECER " + F(outposts.DryDays));
                foreach (ChainItem c in chain.Items)
                {
                    double[] s = l.Start.ContainsKey(c.Item.Index) ? l.Start[c.Item.Index] : new double[5];
                    double made = c.Reading((ChainProbe)0) - s[0], pal = c.Reading((ChainProbe)1) - s[1], del = c.Reading((ChainProbe)2) - s[2], con = c.Reading((ChainProbe)3) - s[3], un = c.Reading((ChainProbe)4) - s[4];
                    consumed += con;
                    unmet += un;
                    // Ciclo de cajas y repuestos: entradas, muelle si se paletiza, entrega y consumo. El combustible va aparte:
                    // sin gasóleo propio lo repone el Alto Mando; con él, cisterna del Alto Mando y la cadena lo señala si no llega.
                    if (c.Discrete)
                    {
                        // Calibres solo de combate (0.0.45): se gastan si las escuadras disparan; sin disparos, sin consumo que exigir.
                        bool combatOnly = outposts.Outposts.All(o => o.LineOf(c.Item) == null || o.LineOf(c.Item).CombatOnly);
                        if (combatOnly && con <= 0 && un <= 0) continue;
                        if (combatOnly ? !(del > 0 && con > 0) : !(made > 0 && (!c.Palletized || pal > 0) && del > 0 && con > 0)) cycle = false;
                        l.CycleItems++;
                    }
                    else if (c.Charged)
                    {
                        bool tanker = g.Context.Services.Get<FleetState>().Units.Any(u => u.Definition.Cargo == CargoRestriction.LiquidOnly);
                        // Con gasóleo propio: o llega en cisterna o la cadena lo señala como eslabón que no llega.
                        bool flagged = del > 0 && con > 0 || c.Critical || c.Coverage(c.Weakest) < SupplyChainState.WeakCoverage;
                        if (del > 0) l.FuelDelivered = true;
                        if (!tanker || !flagged) l.FuelFault = true;
                    }
                    else if (con > 1e-6 || un > 1e-6)
                    {
                        l.FuelFault = true;
                    }

                    // Conservación en los puestos: lo entregado es lo consumido más lo que queda; desde 0.0.95 también lo perdido
                    // con el depósito de un puesto caído y lo evacuado.
                    double inLife = 0, outLife = 0, stockNow = 0, consumedNow = 0, unmetNow = 0, goneNow = 0;
                    foreach (Outpost o in outposts.Outposts)
                    {
                        OutpostUpkeepLine line = o.LineOf(c.Item);
                        if (line == null) continue;
                        inLife += o.Stock.LifetimeIn(c.Item);
                        outLife += o.Stock.LifetimeOut(c.Item);
                        stockNow += o.Stock.Get(c.Item);
                        consumedNow += line.Consumed;
                        unmetNow += line.Unmet;
                        goneNow += line.Lost + line.Evacuated;
                    }

                    if (Math.Abs(inLife - outLife - stockNow) > 1e-6 || Math.Abs(outLife - consumedNow - goneNow) > 1e-6 || Math.Abs(c.Reading((ChainProbe)2) - inLife) > 1e-6
                        || Math.Abs(c.Reading((ChainProbe)3) - consumedNow) > 1e-6 || Math.Abs(c.Reading((ChainProbe)4) - unmetNow) > 1e-6) conservation = false;
                    Line("  " + c.Label + ": DEMANDA " + F(c.Demand) + "/DÍA · ENTRADAS " + F(made) + (c.Palletized ? " · PALETIZADO " + F(pal) : " · SIN PALETIZAR") + " · ENTREGADO "
                        + F(del) + " · CONSUMO " + F(con) + " · DESATENDIDO " + F(un) + " · EN CADENA " + F(c.Inventory) + " (" + F(c.PipelineDays) + " DÍAS: BASE " + F(c.AtBase)
                        + ", DEPÓSITOS " + F(c.AtDepots) + ", EN RUTA " + F(c.InTransit) + ", PUESTOS " + F(c.AtOutposts) + ") · ESLABÓN DÉBIL "
                        + SupplyChainState.Label(c.Weakest) + " " + Pct(c.Coverage(c.Weakest)) + (c.Critical ? " (CRÍTICO)" : string.Empty));
                }

                // Partes diarios: uno por día de cadena; el balance de cada día es la diferencia de los acumulados.
                int expected = (int)(chain.Minute / SupplyChainState.DayMinutes);
                int fullReports = chain.Reports.Count(r => !r.Immediate);
                int immediate = chain.Reports.Count(r => r.Immediate);
                // El registro guarda los últimos partes: el inmediato de la Jefatura sale de él como cualquier otro cuando le siguen
                // MaxReports diarios (0.0.86: con el centro de convoyes antes que el muelle, la Jefatura se constituye días antes).
                bool counts = chain.TotalReports == expected + (g == staffed ? 1 : 0) && chain.Reports.Count == Math.Min(chain.TotalReports, SupplyChainState.MaxReports)
                    && immediate <= (g == staffed ? 1 : 0) && fullReports == chain.Reports.Count - immediate
                    && Math.Abs(g.Context.Counters.Get(LogisticsCounters.ChainReports) - chain.TotalReports) < 1e-9;
                bool texts = chain.Reports.All(r => r.Immediate ? r.Text.StartsWith("PARTE LOGÍSTICO INMEDIATO", StringComparison.Ordinal)
                    : r.Text.StartsWith("PARTE LOGÍSTICO DIARIO N.º " + r.Day + ". ESTADO ", StringComparison.Ordinal));
                if (!counts || !texts) dailies = false;
                long minutes = chain.GreenMinutes + chain.AmberMinutes + chain.RedMinutes;
                if (minutes != chain.Minute || l.ReadinessFaults > 0 || l.Audits < chain.Minute / SupplyChainState.AnalysisMinutes - 2
                    || Math.Abs(g.Context.Counters.Get(LogisticsCounters.ChainRedMinutes) - chain.RedMinutes) > 1e-9) readiness = false;
                double service = consumed + unmet > 0 ? consumed / (consumed + unmet) : 1;
                results[g] = name + ": SERVICIO A LOS PUESTOS " + Pct(service) + " · AUTONOMÍA MÍNIMA " + F(l.MinDays) + " DÍAS (" + l.MinDaysAt + ") · " + l.Audits + " AUDITORÍAS, "
                    + l.DryAudits + " CON UN PUESTO DESABASTECIDO, " + l.ReadinessFaults + " FALTAS DE ESTADO";
                Line(results[g]);
                foreach (DailyLogisticsReport r in chain.Reports.Reverse()) Line("  " + r.Text);
            }

            SupplyChainState sc = staffed.Context.Services.Get<SupplyChainState>();
            SupplyChainState mc = manual.Context.Services.Get<SupplyChainState>();
            LogisticsStaffState staffState = staffed.Context.Services.Get<LogisticsStaffState>();
            LogisticsStaffState manualStaff = manual.Context.Services.Get<LogisticsStaffState>();
            RouteOrderState staffedOrders = staffed.Context.Services.Get<RouteOrderState>();
            RouteOrderState manualOrders = manual.Context.Services.Get<RouteOrderState>();
            Line("JEFATURA: " + staffState.TotalOrders + " ALTAS DE ORDEN · " + staffState.TotalAdjustments + " AJUSTES · " + staffState.TotalPolicies + " POLÍTICAS · "
                + staffState.TotalVehicles + " ALTAS DE VEHÍCULO · " + staffState.TotalRefused + " NEGATIVAS · " + staffedOrders.Orders.Count + " ÓRDENES VIGENTES ("
                + staffedOrders.TotalDispatched + " SALIDAS) · VETOS " + string.Join(", ", staffState.Vetoed));
            for (int i = staffState.Diary.Count - 1; i >= 0; i--) Line("  DIARIO " + staffState.Diary[i].Minute + " · " + staffState.Diary[i].Text);
            Line("MANDO: " + manualOrders.Orders.Count + " ÓRDENES (" + manualOrders.TotalDispatched + " SALIDAS) · JEFATURA CONSTITUIDA SOLA EN EL MIN " + ledgers[manual].UnlockMinute
                + " · SIN DELEGAR: " + manualStaff.TotalOrders + " ALTAS");
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);

            // Servicio comparado sobre los artículos a cargo de Base Central en las dos campañas (el gasóleo propio puede llegar en una antes que en otra).
            double ServiceOf(GameManager g)
            {
                SupplyChainState c = g.Context.Services.Get<SupplyChainState>();
                double con = 0, un = 0;
                foreach (ChainItem i in c.Items)
                {
                    if (!sc.Find(i.Item).Charged || !mc.Find(i.Item).Charged) continue;
                    double[] s = ledgers[g].Start.ContainsKey(i.Item.Index) ? ledgers[g].Start[i.Item.Index] : new double[5];
                    con += i.Reading((ChainProbe)3) - s[3];
                    un += i.Reading((ChainProbe)4) - s[4];
                }

                return con + un > 0 ? con / (con + un) : 1;
            }

            int outpostCount = staffed.Context.Services.Get<OutpostState>().Outposts.Count(o => o.Lines.Count > 0);
            bool served = staffed.Context.Services.Get<OutpostState>().Outposts.Where(o => o.Lines.Count > 0)
                .All(o => staffedOrders.Orders.Any(r => r.Target == o.Node && r.Kind == ConvoyKind.Pallets)
                          || staffState.IsVetoed(LogisticsStaffState.Key(o.Node.Id, false)));
            StandingRouteOrder suspended = staffedOrders.Find(ledgers[staffed].SuspendedId);
            string deletedKey = ledgers[staffed].DeletedKey;

            report.Check("CICLO COMPLETO: en las dos campañas cada artículo a cargo de Base Central pasa por todos los eslabones (entradas, muelle si se paletiza, entrega y consumo; los calibres solo de combate, entregados y gastados si se disparan)",
                cycle && ledgers[staffed].CycleItems >= 6 && ledgers[manual].CycleItems >= 6);
            report.Check("COMBUSTIBLE: a cargo del Alto Mando hasta el gasóleo propio; después, primera cisterna entregada por el Alto Mando y la cadena señala el eslabón que no llega",
                !ledgers[staffed].FuelFault && !ledgers[manual].FuelFault);
            report.Check("CADENA: lo entregado en los puestos es lo consumido, lo perdido con los puestos caídos, lo evacuado y lo que queda, por artículo; consumo y desatendido iguales a los de los puestos", conservation);
            report.Check("PARTE DIARIO: uno por cada 24 h de cadena con su balance; el inmediato del mando no cierra el día; contadores iguales", dailies && ledgers[staffed].ImmediateDay > 0);
            report.Check("ESTADO LOGÍSTICO: minutos por estado iguales a los de cadena; ROJO en cada auditoría con un puesto desabastecido", readiness);
            report.Check("JEFATURA: da servicio permanente a los " + outpostCount + " puestos (palés y gasóleo) sin una sola orden de ruta del mando",
                staffState.TotalOrders >= outpostCount && served && staffState.Owned.Count > 0);
            Phase3Ledger sl = ledgers[staffed];
            StandingRouteOrder takeover = staffedOrders.Find(sl.CommanderId);
            report.Check("JEFATURA: respeta al mando: la orden suspendida no se reactiva en 12 h; la dada de baja no se repone (veto) y la que el mando registra después no la toca",
                suspended != null && suspended.Active && sl.SuspendedStays && deletedKey.Length > 0 && staffState.IsVetoed(deletedKey) && sl.VetoedBeforeTakeover
                && takeover != null && !staffState.Owns(takeover.Id) && staffState.Owns(suspended.Id)
                && staffedOrders.Orders.Count(r => LogisticsStaffState.Key(r.Target.Id, r.Kind == ConvoyKind.Fuel) == deletedKey) == 1
                && Math.Abs(takeover.Threshold - RouteOrderState.DefaultThreshold) < 1e-9 && takeover.MaxInFlight == 1);
            // 0.0.51: con las bonificaciones de DF y PN la campaña cambia de trayectoria y el servicio de una sola semilla
            // oscila varios puntos entre columnas (99/96 sin la chatarra de ZI, 94/98 con ella). 0.0.58: la moral de las
            // escuadras (puesto sin abastecimiento → moral baja → menos fuego, más bajas y otro gasto) vuelve a mover la
            // trayectoria: 93.4/98.4 en esta semilla. Margen de 6 puntos.
            report.Check("JEFATURA FRENTE AL MANDO: servicio a los puestos a menos de 6 puntos del mando que fija las órdenes y no vuelve a tocarlas",
                ServiceOf(staffed) + 0.06 >= ServiceOf(manual));
            report.Check("AUTORIZACIÓN: en la campaña del mando la Jefatura se constituye sola tras 25 convoyes cumplidos con órdenes permanentes autorizadas; sin delegar no actúa",
                ledgers[manual].UnlockMinute > 0 && manualStaff.TotalOrders == 0 && manualStaff.TotalAdjustments == 0 && manualStaff.TotalPolicies == 0);
            report.Check("CADENA: gemela de la JEFATURA guardada en el día 9, idéntica hasta el final", reloadMatches && staffed.ComputeStateHash() == twin.ComputeStateHash());

            long measured = tps * 600L;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            twin.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE DE LA PARTIDA COMPLETA (INDUSTRIA, LOGÍSTICA, CADENA Y JEFATURA): " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO");
            report.Check("CADENA Y JEFATURA: partida completa estable (< 150 µs y < 512 B por ciclo)", usPerTick < 150 && bytesPerTick < 512);
            PanelRefreshCheck(report, staffed, "FASE 3", false);
            staffed.Dispose();
            manual.Dispose();
            twin.Dispose();
        }

        private static double Share(long minutes, SupplyChainState chain)
        {
            long all = chain.GreenMinutes + chain.AmberMinutes + chain.RedMinutes;
            return all > 0 ? (double)minutes / all : 0;
        }

        /// <summary>
        /// Mando de la fase 3 sin autorizaciones regaladas. Hasta tener órdenes permanentes (MANDO) o
        /// la Jefatura constituida (JEFATURA), cada 20 min despacha un convoy rápido de palés al
        /// puesto con menos autonomía sin convoy en camino (y de gasóleo si hay cisterna). Con el
        /// gasóleo autorizado ordena una cisterna. MANDO: con las órdenes permanentes registra las
        /// doce de 0.0.33 y no vuelve a tocarlas. JEFATURA: no registra ninguna; constituida la
        /// Jefatura le delega las tres competencias; 24 h después suspende una orden de gasóleo de
        /// la Jefatura y da de baja una de palés; 36 h después pide un parte inmediato.
        /// </summary>
        private static void Phase3Logistics(GameManager g, int minute, bool delegated, Phase3Ledger ledger)
        {
            SimulationContext context = g.Context;
            if (minute == 1)
            {
                context.Modifiers.SetSource("scenario.calm", new[] { new StatModifier(StatKeys.OutpostUpkeep, ModifierKind.Percent, -0.5) });
                return;
            }

            UnlockState unlocks = context.Services.Get<UnlockState>();
            if (!ledger.TankerOrdered && minute % 60 == 30 && unlocks.IsUnlocked("unl.lines.diesel"))
            {
                // El mando pide una cisterna en cuanto se autoriza el gasóleo (reintenta cada hora hasta tenerla).
                FleetState fleet = context.Services.Get<FleetState>();
                VehicleDefinition tanker;
                if (fleet.Catalog.Vehicles.TryGet("veh.tanker", out tanker) && (fleet.Count(tanker) > 0 || fleet.Queue.Any(q => q.Definition == tanker))) ledger.TankerOrdered = true;
                else g.Enqueue(new OrderVehicleCommand("veh.tanker"));
            }

            RouteOrderState orders = context.Services.Get<RouteOrderState>();
            LogisticsStaffState staff = context.Services.Get<LogisticsStaffState>();
            if (!delegated && !ledger.OrdersSet && RouteOrderSystem.IsUnlocked(context))
            {
                ledger.OrdersSet = true;
                ledger.HandoverMinute = minute;
                foreach (SectorDefinition sector in context.Services.Get<GameCatalog>().Sectors)
                {
                    g.Enqueue(new CreateRouteOrderCommand(string.Empty, sector.Id, ConvoyKind.Pallets));
                    g.Enqueue(new CreateRouteOrderCommand(string.Empty, sector.Id, ConvoyKind.Fuel));
                }

                // 0.0.86: el centro de convoyes abre con la primera línea, antes que el muelle, y el parque rueda días más
                // con los convoyes de cajas sueltas: el mando fija con las órdenes la política del taller del parque.
                g.Enqueue(new SetRepairPolicyCommand(RepairPolicy.Below60, true));
                return;
            }

            if (delegated && !ledger.OrdersSet && LogisticsStaffSystem.IsUnlocked(context))
            {
                ledger.OrdersSet = true;
                ledger.HandoverMinute = minute;
                g.Enqueue(new SetStaffDelegationCommand(StaffDelegation.Supply, true));
                g.Enqueue(new SetStaffDelegationCommand(StaffDelegation.Protection, true));
                g.Enqueue(new SetStaffDelegationCommand(StaffDelegation.Means, true));
                return;
            }

            if (!ledger.OrdersSet)
            {
                if (minute % 20 == 0) Phase3Quick(g);
                return;
            }

            if (!delegated) return;
            if (minute == ledger.HandoverMinute + 1440)
            {
                // El mando suspende una orden de gasóleo de la Jefatura y da de baja una de palés.
                StandingRouteOrder fuel = orders.Orders.FirstOrDefault(r => staff.Owns(r.Id) && r.Kind == ConvoyKind.Fuel && r.Active)
                    ?? orders.Orders.FirstOrDefault(r => staff.Owns(r.Id) && r.Active);
                StandingRouteOrder pallets = orders.Orders.LastOrDefault(r => staff.Owns(r.Id) && r.Kind == ConvoyKind.Pallets && (fuel == null || r.Id != fuel.Id));
                if (fuel != null)
                {
                    ledger.SuspendedId = fuel.Id;
                    g.Enqueue(new ConfigureRouteOrderCommand(fuel.Id, RouteOrderSetting.Active, 1));
                }

                if (pallets != null)
                {
                    ledger.DeletedId = pallets.Id;
                    ledger.DeletedKey = LogisticsStaffState.Key(pallets.Target.Id, false);
                    g.Enqueue(new DeleteRouteOrderCommand(pallets.Id));
                }
            }

            // Mientras el mando la tiene suspendida (12 h), la Jefatura no la reactiva; después la reactiva el propio mando.
            if (minute > ledger.HandoverMinute + 1440 && minute < ledger.HandoverMinute + 2160 && ledger.SuspendedId > 0)
            {
                StandingRouteOrder s = orders.Find(ledger.SuspendedId);
                if (s == null || s.Active) ledger.SuspendedStays = false;
            }

            if (minute == ledger.HandoverMinute + 2160 && ledger.SuspendedId > 0) g.Enqueue(new ConfigureRouteOrderCommand(ledger.SuspendedId, RouteOrderSetting.Active, 1));

            // Dos horas después de la baja, el mando registra su propia orden para ese puesto: la gobierna él.
            if (minute == ledger.HandoverMinute + 1560 && ledger.DeletedId > 0)
            {
                ledger.VetoedBeforeTakeover = staff.IsVetoed(ledger.DeletedKey) && !orders.Orders.Any(r => LogisticsStaffState.Key(r.Target.Id, r.Kind == ConvoyKind.Fuel) == ledger.DeletedKey);
                foreach (Outpost o in context.Services.Get<OutpostState>().Outposts)
                {
                    if (LogisticsStaffState.Key(o.Node.Id, false) == ledger.DeletedKey) g.Enqueue(new CreateRouteOrderCommand(string.Empty, o.Node.Id, ConvoyKind.Pallets));
                }

                ledger.TakeoverPending = true;
            }

            if (ledger.TakeoverPending)
            {
                StandingRouteOrder mine = orders.Orders.FirstOrDefault(r => LogisticsStaffState.Key(r.Target.Id, r.Kind == ConvoyKind.Fuel) == ledger.DeletedKey);
                if (mine != null)
                {
                    ledger.TakeoverPending = false;
                    ledger.CommanderId = mine.Id;
                }
            }

            if (minute == ledger.HandoverMinute + 2160)
            {
                g.Enqueue(new RequestLogisticsReportCommand());
                ledger.ImmediateMinute = minute;
            }

            if (ledger.ImmediateMinute > 0 && ledger.ImmediateDay < 0)
            {
                DailyLogisticsReport r = context.Services.Get<SupplyChainState>().Reports.FirstOrDefault(x => x.Immediate);
                if (r != null) ledger.ImmediateDay = r.Day;
            }
        }

        /// <summary>
        /// Balance horario de Base Central con el centro de convoyes en servicio: el Alto Mando remite
        /// a otros frentes lo que pasa de cuatro días de consumo de los puestos (cajas sueltas primero,
        /// después palés enteros) y completa con remesa lo que no llega a un día y medio de consumo,
        /// del mismo artículo, en cajas sueltas (el muelle las paletiza) o gasóleo. La fábrica sigue
        /// produciendo: la remesa solo cubre los calibres que aún no fabrica o no fabrica bastante,
        /// para que la campaña mida la logística y no la industria.
        /// </summary>
        private static void Phase3Balance(GameManager g, Phase3Ledger ledger)
        {
            SimulationContext context = g.Context;
            if (!OutpostSystem.IsActive(context)) return;
            EconomyState eco = context.Services.Get<EconomyState>();
            Logistics.Dock.DockState dock = context.Services.Get<Logistics.Dock.DockState>();
            SupplyChainState chain = context.Services.Get<SupplyChainState>();
            double factor = OutpostSystem.Factor(context);
            bool docked = Logistics.Dock.DockSystem.IsUnlocked(context);
            foreach (ChainItem c in chain.Items)
            {
                // Solo cajas de munición: los repuestos los necesita también el taller y el gasóleo, los grupos y el parque.
                if (eco.Catalog[c.Item].Category != ItemCategory.Supply) continue;
                double demand = 0;
                foreach (Outpost o in context.Services.Get<OutpostState>().Outposts)
                {
                    OutpostUpkeepLine line = o.LineOf(c.Item);
                    if (line != null) demand += line.PerDay * factor;
                }

                Logistics.Dock.PalletRule rule = dock.RuleForBox(c.Item);
                double perPallet = rule != null ? rule.BoxesPerPallet : 0;
                double loose = eco.Base.Get(c.Item);
                double pallets = rule != null ? eco.Base.Get(rule.Pallet) : 0;
                double have = loose + pallets * perPallet;
                double excess = have - Math.Max(4 * demand, c.Palletized ? 2 * c.PerPallet : 0);
                if (excess > 0)
                {
                    double fromLoose = Math.Min(loose, Math.Floor(excess));
                    if (fromLoose > 0) ledger.Surplus += eco.Base.Remove(c.Item, fromLoose);
                    excess -= fromLoose;
                    if (perPallet > 0)
                    {
                        double whole = Math.Min(pallets, Math.Floor(excess / perPallet + 1e-9));
                        if (whole > 0) ledger.Surplus += eco.Base.Remove(rule.Pallet, whole) * perPallet;
                    }
                }
                else if (!c.Liquid && demand > 0 && have < Floor(c, demand, docked))
                {
                    // Al menos un palé completo: el muelle no paletiza palés incompletos.
                    double gap = Floor(c, demand, docked) - have;
                    if (c.Discrete) gap = Math.Ceiling(gap);
                    double added = eco.Base.Add(c.Item, gap);
                    if (c.Liquid) ledger.RemittedLiters += added;
                    else ledger.Remitted += added;
                }
            }
        }

        /// <summary>
        /// Existencias mínimas de cajas en Base Central que repone el Alto Mando. Con muelle, día y medio de
        /// demanda y al menos un palé. 0.0.86: el centro de convoyes abre antes que el muelle; hasta el muelle
        /// la remesa solo cubre medio día de demanda en cajas sueltas y el resto lo fabrican las líneas propias,
        /// que siguen en marcha y llegan a las cajas que habilitan el muelle.
        /// </summary>
        private static double Floor(ChainItem c, double demand, bool docked)
        {
            return docked ? Math.Max(1.5 * demand, c.Palletized ? c.PerPallet : 0) : 0.5 * demand;
        }

        /// <summary>
        /// Convoy rápido cada 20 min: palés al puesto con menos autonomía en artículos que Base
        /// Central tiene (sueltos o en palé) y gasóleo al puesto con menos días de combustible, en
        /// los dos casos sin convoy propio en camino.
        /// </summary>
        private static void Phase3Quick(GameManager g)
        {
            SimulationContext context = g.Context;
            OutpostState outposts = context.Services.Get<OutpostState>();
            ConvoyState convoys = context.Services.Get<ConvoyState>();
            if (!OutpostSystem.IsActive(context) || !outposts.Initialized) return;
            double factor = OutpostSystem.Factor(context);
            GameCatalog catalog = context.Services.Get<GameCatalog>();
            EconomyState eco = context.Services.Get<EconomyState>();
            Logistics.Dock.DockState dock = context.Services.Get<Logistics.Dock.DockState>();
            Outpost driest = null, thirsty = null;
            double driestDays = double.PositiveInfinity, thirstyDays = double.PositiveInfinity;
            foreach (Outpost o in outposts.Outposts)
            {
                if (o.Lines.Count == 0 || convoys.Convoys.Any(c => c.Target == o.Node && c.Phase != ConvoyPhase.Return)) continue;
                foreach (OutpostUpkeepLine line in o.Lines)
                {
                    double days = o.DaysOf(line, factor);
                    bool fuel = catalog.Items[line.Item].StorageClass == StorageClass.Fuel;
                    Logistics.Dock.PalletRule rule = fuel ? null : dock.RuleForBox(line.Item);
                    bool available = eco.Base.Get(line.Item) >= 1 || rule != null && eco.Base.Get(rule.Pallet) >= 1;
                    if (fuel && days < thirstyDays)
                    {
                        thirsty = o;
                        thirstyDays = days;
                    }
                    else if (!fuel && available && days < driestDays)
                    {
                        driest = o;
                        driestDays = days;
                    }
                }
            }

            if (driest != null && driestDays < OutpostState.RecoverDays * 2) g.Enqueue(new QuickConvoyCommand(driest.Sector.Id, ConvoyKind.Pallets));
            if (thirsty != null && thirsty != driest && thirstyDays < OutpostState.RecoverDays * 2) g.Enqueue(new QuickConvoyCommand(thirsty.Sector.Id, ConvoyKind.Fuel));
        }

        /// <summary>Cada 10 min de cadena: el estado logístico responde a los puestos (ROJO con alguno desabastecido).</summary>
        private static void Phase3Audit(GameManager g, int minute, Phase3Ledger l)
        {
            SupplyChainState chain = g.Context.Services.Get<SupplyChainState>();
            if (!chain.Started) return;
            if (l.Start.Count == 0)
            {
                foreach (ChainItem c in chain.Items) l.Start[c.Item.Index] = Enumerable.Range(0, ChainItem.Probes).Select(k => c.Reading((ChainProbe)k)).ToArray();
            }

            if (chain.Minute % SupplyChainState.AnalysisMinutes != 0) return;
            l.Audits++;
            OutpostState outposts = g.Context.Services.Get<OutpostState>();
            double factor = OutpostSystem.Factor(g.Context);
            bool dry = false;
            foreach (Outpost o in outposts.Outposts)
            {
                if (o.Lines.Count == 0) continue;
                double days = o.Autonomy(factor);
                if (days < l.MinDays)
                {
                    l.MinDays = days;
                    l.MinDaysAt = o.Callsign + " EN EL MIN " + minute;
                }

                if (o.Lines.Any(x => x.Dry)) dry = true;
            }

            if (dry)
            {
                l.DryAudits++;
                if (chain.Readiness != LogisticsReadiness.Red) l.ReadinessFaults++;
            }
        }
    }
}
