using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat.Alerts;
using Retaguardia.Combat.Evacuation;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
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
        private const int EvMaxDays = 10;
        private const int EvRefillMinutes = 360;
        private const string EvSector = "sec.industrial_zone";

        /// <summary>Seguimiento de una columna del escenario de evacuación.</summary>
        private sealed class EvacuationLedger
        {
            public readonly string Plan;
            public readonly Data.Definitions.SectorStatus Trigger;
            public readonly PerimeterModel Front = new PerimeterModel();
            public readonly HashSet<int> Abandoned = new HashSet<int>();
            public readonly HashSet<int> Saved = new HashSet<int>();
            public readonly HashSet<int> SavedHeavy = new HashSet<int>();
            public readonly List<SquadKind> Order = new List<SquadKind>();
            public readonly List<string> Callsigns = new List<string>();
            public int AmberAt = -1, RedAt = -1, OrderedAt = -1, ResolvedAt = -1, FallAt = -1;
            public EvacuationOutcome Outcome;
            public string Forecast = string.Empty, OrderText = string.Empty, FallText = string.Empty, Sitrep = string.Empty, PanelNext = string.Empty;
            public int IntactAfter = -1, Killed;
            public double Kg, Boxes;
            public int Refreshes, ReadOnlyBreaks, HeldOrders;
            public bool AlertAuto;
            public long Ticks;
            public double Micros, Bytes;

            public EvacuationLedger(string plan, Data.Definitions.SectorStatus trigger)
            {
                Plan = plan;
                Trigger = trigger;
            }
        }

        /// <summary>
        /// 0.0.54: evacuación de un sector en flujo real. Cuatro campañas con la misma semilla y la amenaza
        /// natural; todos los puestos se reponen salvo ZI, que se queda sin munición y se viene abajo. SIN
        /// EVACUAR deja que caiga. PARCIAL, con ZI en ÁMBAR, ordena el repliegue de armas pesadas desde el panel
        /// del sector: el depósito sale a Base Central con la reserva de combate y las armas pesadas se
        /// repliegan por escalones mientras los fusileros sostienen el sector. TOTAL, con ZI en ROJO, ordena la
        /// evacuación total: escalones, retaguardia al final y cesión del sector; su gemela se guarda y se
        /// carga en plena evacuación. Comprueba la caída sin evacuar, la saca y el repliegue, la cesión con las
        /// posiciones intactas y sin armas abandonadas, el acuse de oficio de la alerta, el parte, el panel, la
        /// gemela y el coste.
        /// </summary>
        private static void Evacuation(Report report, ulong seed)
        {
            GameManager none = Program.CreateGame(seed);
            GameManager partial = Program.CreateGame(seed);
            GameManager total = Program.CreateGame(seed);
            GameManager twin = Program.CreateGame(seed);
            foreach (GameManager g in new[] { none, partial, total, twin })
            {
                g.Start();
                g.Step(1);
            }

            var ledgers = new Dictionary<GameManager, EvacuationLedger>
            {
                [none] = new EvacuationLedger(string.Empty, Data.Definitions.SectorStatus.Fallen),
                [partial] = new EvacuationLedger("evp.heavy", Data.Definitions.SectorStatus.Amber),
                [total] = new EvacuationLedger("evp.full", Data.Definitions.SectorStatus.Red),
                [twin] = new EvacuationLedger("evp.full", Data.Definitions.SectorStatus.Red),
            };
            int tps = none.Config.TicksPerSecond;
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;
            for (int minute = 1; minute <= EvMaxDays * 1440; minute++)
            {
                foreach (GameManager g in new[] { none, partial, total, twin })
                {
                    EvacuationSupplyOf(g, minute);
                    EvacuationOrdersOf(g, minute, ledgers[g]);
                }

                foreach (GameManager g in new[] { none, partial, total, twin })
                {
                    EvacuationLedger l = ledgers[g];
                    EvacuationState s = g.Context.Services.Get<EvacuationState>();
                    if (g == total && s.Operations.Count > 0)
                    {
                        long before = GC.GetAllocatedBytesForCurrentThread();
                        var watch = System.Diagnostics.Stopwatch.StartNew();
                        g.Step(tps);
                        watch.Stop();
                        l.Ticks += tps;
                        l.Micros += watch.Elapsed.TotalMilliseconds * 1000.0;
                        l.Bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                    }
                    else g.Step(tps);
                }

                foreach (GameManager g in new[] { none, partial, total, twin }) ObserveEvacuation(g, minute, ledgers[g]);

                // Gemela de TOTAL guardada y cargada en plena evacuación, con escalones ya en marcha.
                EvacuationState ts = twin.Context.Services.Get<EvacuationState>();
                if (!reloaded && ts.Operations.Count == 1 && ts.Operations[0].Squads >= 2 && !ts.Operations[0].CedeOrdered)
                {
                    reloaded = true;
                    reloadMinute = minute;
                    reloadState = ts.SitrepClause();
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                    bool sameHash = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    EvacuationState b = loaded ? load.Game.Context.Services.Get<EvacuationState>() : null;
                    bool sameOp = b != null && b.Operations.Count == 1 && b.Operations[0].Squads == ts.Operations[0].Squads && b.Operations[0].NextEchelon == ts.Operations[0].NextEchelon
                                  && Math.Abs(b.Operations[0].LiftedKg - ts.Operations[0].LiftedKg) < 1e-9 && b.SitrepClause() == ts.SitrepClause();
                    reloadMatches = loaded && sameHash && sameOp;
                    if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA") + (sameOp ? string.Empty : " · OPERACIÓN DISTINTA");
                    EvacuationLedger lt = ledgers[twin];
                    ledgers.Remove(twin);
                    twin.Dispose();
                    twin = load.Game;
                    ledgers[twin] = lt;
                }

                EvacuationLedger ln = ledgers[none], lp = ledgers[partial], lc = ledgers[total];
                if (ln.FallAt > 0 && lc.FallAt > 0 && lc.ResolvedAt > 0 && lp.ResolvedAt > 0 && minute >= Math.Max(ln.FallAt, Math.Max(lc.FallAt, lp.ResolvedAt)) + 360) break;
            }

            bool twinSame = reloaded && twin.ComputeStateHash() == total.ComputeStateHash();
            EvacuationLedger n = ledgers[none], p = ledgers[partial], t = ledgers[total];
            EvacuationState ep = partial.Context.Services.Get<EvacuationState>(), et = total.Context.Services.Get<EvacuationState>(), en = none.Context.Services.Get<EvacuationState>();
            foreach (var row in new[] { ("SIN EVACUAR", n), ("PARCIAL", p), ("TOTAL", t) })
            {
                EvacuationLedger l = row.Item2;
                Line(row.Item1 + ": ÁMBAR " + Minute(l.AmberAt) + " · ROJO " + Minute(l.RedAt) + (l.OrderedAt > 0 ? " · ORDEN " + Minute(l.OrderedAt) + " · " + EvacuationState.OutcomeText(l.Outcome) + " " + Minute(l.ResolvedAt) : string.Empty)
                     + " · ZI " + (l.FallAt > 0 ? (l.Outcome == EvacuationOutcome.Ceded && l.OrderedAt > 0 ? "CEDIDO " : "CAÍDO ") + Minute(l.FallAt) : "EN PIE"));
                Line("   " + l.Saved.Count + " ESCUADRAS REPLEGADAS (" + l.SavedHeavy.Count + " ARMAS PESADAS) · " + l.Abandoned.Count + " ABANDONAN SU MATERIAL · " + l.Killed + (l.Killed == 1 ? " MUERTO AL SALIR · " : " MUERTOS AL SALIR · ")
                     + EvacuationState.Kg(l.Kg) + " DEL DEPÓSITO EN BASE CENTRAL (" + EvacuationState.Count(l.Boxes) + " CAJAS)" + (l.IntactAfter >= 0 ? " · " + l.IntactAfter + " POSICIONES EN PIE TRAS LA CAÍDA" : string.Empty)
                     + (l.Callsigns.Count > 0 ? " · ORDEN DE SALIDA " + string.Join(", ", l.Callsigns) : string.Empty));
                if (l.Forecast.Length > 0) Line("   PREVISIÓN DEL PANEL: " + l.Forecast);
                if (l.OrderText.Length > 0) Line("   " + l.OrderText);
                if (l.FallText.Length > 0) Line("   " + l.FallText);
            }

            Line("PANEL EN CURSO (TOTAL): " + t.PanelNext);
            Line("CLÁUSULA DEL PARTE DE SITUACIÓN EN CURSO: " + t.Sitrep);
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);

            report.Check("SIN EVACUAR: ZI se queda sin munición, cae y la guarnición se repliega dejando atrás su material, con el depósito perdido y sus posiciones arrasadas",
                n.FallAt > 0 && n.Abandoned.Count > 0 && n.Saved.Count == 0 && n.FallText.Contains("DEPÓSITO DEL PUESTO PERDIDO") && n.IntactAfter == 0 && en.TotalOrdered == 0);
            report.Check("PARCIAL: en ÁMBAR, el depósito sale a Base Central y las armas pesadas se repliegan por escalones (morteros y contracarro primero) sin abandonar nada; los fusileros sostienen el sector",
                p.OrderedAt > 0 && p.AmberAt > 0 && p.OrderedAt >= p.AmberAt && p.Kg > 0 && p.SavedHeavy.Count >= 2 && p.SavedHeavy.Count == p.Saved.Count && p.Order.Count > 0 && p.Order[0] != SquadKind.Rifle
                && p.Outcome == EvacuationOutcome.Completed && p.Abandoned.Count < n.Abandoned.Count && ep.TotalCompleted == 1);
            report.Check("TOTAL: en ROJO, toda la guarnición sale por escalones, la retaguardia de fusileros la última, y el sector se cede sin armas abandonadas",
                t.OrderedAt > 0 && t.RedAt > 0 && t.Outcome == EvacuationOutcome.Ceded && t.Abandoned.Count == 0 && t.Saved.Count > 0 && t.Order.Count > 0 && t.Order[t.Order.Count - 1] == SquadKind.Rifle
                && et.TotalCeded == 1);
            report.Check("CESIÓN: el sector cedido conserva sus posiciones para la recaptura, da su parte INMEDIATO y la alerta de sector perdido se acusa de oficio",
                t.IntactAfter > n.IntactAfter && t.FallText.Contains("SECTOR CEDIDO TRAS SU EVACUACIÓN") && t.FallText.Contains("POSICIONES INTACTAS PARA LA RECAPTURA") && t.AlertAuto);
            report.Check("BALANCE: evacuar salva hombres y material que la caída habría perdido",
                t.Saved.Count > n.Saved.Count && t.Abandoned.Count < n.Abandoned.Count && p.Abandoned.Count < n.Abandoned.Count && t.Kg + p.Kg > 0);
            report.Check("PARTES Y PANEL: cláusula de evacuaciones para el parte de situación, previsión y siguiente escalón en el panel; el panel solo lee",
                t.Sitrep.Contains("EVACUACIONES EN CURSO: ZI (TOTAL)") && t.Forecast.Contains("EL SECTOR SE CEDE") && t.PanelNext.Length > 0 && t.Refreshes > 0 && t.ReadOnlyBreaks == 0 && p.ReadOnlyBreaks == 0);
            report.Check("EVACUACIÓN: gemela guardada en plena evacuación, idéntica hasta el final", reloadMatches && twinSame);

            double us = t.Ticks > 0 ? t.Micros / t.Ticks : 0, bytes = t.Ticks > 0 ? t.Bytes / t.Ticks : 0;
            Line("COSTE DURANTE LA EVACUACIÓN TOTAL: " + us.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + bytes.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO EN " + t.Ticks + " CICLOS");
            report.Check("EVACUACIÓN: coste estable durante la operación (< 60 µs y < 256 B por ciclo)", t.Ticks > 0 && us < 60 && bytes < 256);
            none.Dispose();
            partial.Dispose();
            total.Dispose();
            twin.Dispose();
        }

        /// <summary>Base Central con combustible y repuestos; todos los puestos repuestos salvo ZI.</summary>
        private static void EvacuationSupplyOf(GameManager g, int minute)
        {
            if (minute == 1)
            {
                UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently(PerimeterState.Unlock);
                return;
            }

            if (minute % EvRefillMinutes != 0) return;
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            foreach (var (key, level) in new[] { ("res.fuel", 360.0), ("res.parts", 96.0), ("res.scrap", 480.0) })
            {
                ItemId item = eco.Catalog.Require(key);
                if (eco.Base.Get(item) < level) eco.Base.SetAmount(item, Math.Min(level, eco.Base.Ceiling(item)));
            }

            OutpostState outposts = g.Context.Services.Get<OutpostState>();
            if (!outposts.Initialized) return;
            foreach (Outpost o in outposts.Outposts)
            {
                if (o.Fallen || o.Sector.Id == EvSector) continue;
                foreach (OutpostUpkeepLine line in o.Lines)
                {
                    double target = Math.Ceiling(o.RateOf(line, 1) * OutpostState.InitialDays);
                    if (o.Stock.Get(line.Item) < target) o.Stock.SetAmount(line.Item, target);
                }
            }
        }

        /// <summary>El mando ordena el plan de la columna desde el panel del sector en cuanto ZI llega a su estado.</summary>
        private static void EvacuationOrdersOf(GameManager g, int minute, EvacuationLedger l)
        {
            if (l.Plan.Length == 0 || l.OrderedAt > 0 || minute % 5 != 0) return;
            PerimeterState perimeter = g.Context.Services.Get<PerimeterState>();
            if (!perimeter.Active) return;
            FrontSector zi = perimeter.Find(EvSector);
            if (zi == null || zi.Fallen) return;
            EvacuationState s = g.Context.Services.Get<EvacuationState>();
            if (s.StatusOf(zi) < l.Trigger) return;
            l.Front.Select(EvSector);
            l.Front.Refresh(g);
            EvacuationPlanRow row = l.Front.Evacuation.Plans.FirstOrDefault(r => r.Id == l.Plan);
            if (row == null || !row.CanOrder) return;
            l.Forecast = row.Text;
            if (EvacuationPanel.Order(g, l.Front.Evacuation, row) == null) return;
            l.OrderedAt = minute;
        }

        private static void ObserveEvacuation(GameManager g, int minute, EvacuationLedger l)
        {
            PerimeterState perimeter = g.Context.Services.Get<PerimeterState>();
            if (!perimeter.Active) return;
            FrontSector zi = perimeter.Find(EvSector);
            EvacuationState s = g.Context.Services.Get<EvacuationState>();
            GarrisonState garrison = g.Context.Services.Get<GarrisonState>();
            SectorIntegrity si = s.Integrity.Of(zi);
            if (si == null) return;
            if (l.AmberAt < 0 && si.Status >= Data.Definitions.SectorStatus.Amber && !zi.Fallen) l.AmberAt = minute;
            if (l.RedAt < 0 && si.Status >= Data.Definitions.SectorStatus.Red && !zi.Fallen) l.RedAt = minute;
            foreach (Squad q in garrison.Squads)
            {
                if (q.Sector != zi || q.Status != SquadStatus.Withdrawing) continue;
                if (q.Abandoned) l.Abandoned.Add(q.Id);
                else if (l.OrderedAt > 0 && l.Saved.Add(q.Id))
                {
                    l.Order.Add(q.Definition.Kind);
                    l.Callsigns.Add(q.Callsign);
                    if (EvacuationState.IsHeavy(q.Definition)) l.SavedHeavy.Add(q.Id);
                }
            }

            EvacuationOperation op = s.OperationIn(zi);
            if (op != null)
            {
                l.Kg = op.LiftedKg;
                l.Boxes = op.LiftedBoxes;
                l.Killed = op.Killed;
                if (l.OrderText.Length == 0)
                {
                    LogEntry e = g.Log.FindLatestContaining("ORDEN DE " + op.Plan.Name);
                    if (e.IsValid) l.OrderText = e.Message;
                }

                // Cláusula que lleva el parte de situación mientras dura la evacuación.
                if (l.Sitrep.Length == 0 && op.Echelons > 0) l.Sitrep = s.SitrepClause();
                if (minute % 30 == 0)
                {
                    ulong before = g.ComputeStateHash();
                    l.Front.Select(EvSector);
                    l.Front.Refresh(g);
                    l.Refreshes++;
                    if (g.ComputeStateHash() != before) l.ReadOnlyBreaks++;
                    if (l.PanelNext.Length == 0 && l.Front.Evacuation.NextText.StartsWith("SIGUIENTE ESCALÓN", StringComparison.Ordinal)) l.PanelNext = l.Front.Evacuation.OperationText + " · " + l.Front.Evacuation.NextText;
                }
            }
            else if (l.OrderedAt > 0 && l.ResolvedAt < 0 && s.History.Count > 0)
            {
                EvacuationRecord r = s.History[0];
                l.ResolvedAt = minute;
                l.Outcome = r.Outcome;
                l.Kg = r.Kg;
                l.Boxes = r.Boxes;
                l.Killed = r.Killed;
            }

            Logistics.Orders.RouteOrderState orders;
            if (g.Context.Services.TryGet(out orders))
            {
                foreach (var o in orders.Orders) if (o.Hold == Logistics.Orders.RouteOrderHold.Closed && o.HoldDetail.Contains("EN EVACUACIÓN")) l.HeldOrders++;
            }

            if (l.FallAt < 0 && zi.Fallen)
            {
                l.FallAt = minute;
                l.IntactAfter = zi.Positions.Count(x => x.Built && x.Integrity > 0);
                LogEntry fall = g.Log.FindLatestContaining(si.Ceded ? "SECTOR CEDIDO TRAS SU EVACUACIÓN (ANTES" : "DEPÓSITO DEL PUESTO PERDIDO");
                l.FallText = fall.IsValid ? fall.Message : si.FallText;
                if (l.OrderedAt < 0) l.Killed = 0;
            }

            if (zi.Fallen && si.Ceded && !l.AlertAuto)
            {
                FrontAlertState alerts = g.Context.Services.Get<FrontAlertState>();
                FrontAlert a = alerts.Active ? alerts.Of(zi, AlertKind.Integrity) : null;
                if (a != null && a.Acknowledged && a.Detail.Contains("SECTOR CEDIDO TRAS SU EVACUACIÓN") && g.Log.FindLatestContaining("ACUSE AUTOMÁTICO: CESIÓN ORDENADA").IsValid) l.AlertAuto = true;
            }
        }
    }
}
