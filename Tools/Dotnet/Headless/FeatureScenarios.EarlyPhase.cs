using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Industry;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Progression.Opening;
using Retaguardia.Progression.Unlocks;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>Perfil de mando para la fase temprana: cada cuántos minutos de campaña (segundos reales a x1) revisa la base y con qué lote encola.</summary>
        private sealed class EarlyProfile
        {
            public EarlyProfile(string name, int period, int batch)
            {
                Name = name;
                Period = period;
                Batch = batch;
            }

            public string Name { get; }

            public int Period { get; }

            public int Batch { get; }
        }

        /// <summary>Resultado de una apertura medida.</summary>
        private sealed class EarlyRun
        {
            public readonly Dictionary<string, long> Milestones = new Dictionary<string, long>(StringComparer.Ordinal);
            public long Orders30;
            public long Orders10;
            public double Boxes30;
            public double Falls30;
            public double Unmet30;
            public double Casualties30;
            public double MinAutonomy30 = double.PositiveInfinity;
            public long LinkedAt = -1;
            public string Stages = string.Empty;
        }

        /// <summary>
        /// BALANCE DE FASE TEMPRANA (0.0.86): los primeros 30 minutos reales a x1 (minuto de campaña 1800 desde el inicio)
        /// con tres perfiles de mando (revisión cada 5, 15 y 30 s con lote ×1, ×2 y ×3), un control sin el plan de apertura
        /// y el plan completo hasta la responsabilidad plena con una gemela guardada y cargada en el relevo.
        /// </summary>
        private static void EarlyPhase(Report report, ulong seed)
        {
            var profiles = new[] { new EarlyProfile("DISCIPLINADO", 5, 1), new EarlyProfile("METÓDICO", 15, 2), new EarlyProfile("PAUSADO", 30, 3) };
            var runs = new List<EarlyRun>();
            GameCatalog catalog = GameCatalog.LoadDefault();
            OpeningCatalog plan = catalog.Opening;
            foreach (EarlyProfile p in profiles)
            {
                EarlyRun run = EarlyOpening(seed, p, 1800, false);
                runs.Add(run);
                var sb = new System.Text.StringBuilder(p.Name).Append(" (CADA ").Append(p.Period).Append(" S, LOTE ×").Append(p.Batch).Append("):");
                foreach (KeyValuePair<string, long> kv in run.Milestones) sb.Append(' ').Append(kv.Key).Append('=').Append(kv.Value.ToString(CultureInfo.InvariantCulture));
                Line(sb.ToString());
                Line("  ÓRDENES " + run.Orders10 + " EN 10 MIN, " + run.Orders30 + " EN 30 MIN (" + F(run.Orders30 / 30.0) + "/MIN) · CAJAS " + F(run.Boxes30) + " · AUT.MIN " + F(run.MinAutonomy30)
                    + " D · NO ATENDIDO " + F(run.Unmet30) + " · CAÍDAS " + F(run.Falls30) + " · BAJAS " + F(run.Casualties30) + " · FASES " + run.Stages);
                bool windows = true;
                string late = string.Empty;
                foreach (OpeningDefinition d in plan.Milestones)
                {
                    long at;
                    bool ok = run.Milestones.TryGetValue(d.Abbreviation, out at) && at >= 0 && at <= d.To && (p.Period > 5 || at >= d.From);
                    if (!ok) late += " " + d.Abbreviation + "=" + (run.Milestones.TryGetValue(d.Abbreviation, out at) ? at : -1);
                    windows &= ok;
                }

                long link = Get(run, "ENLACE"), delivery = Get(run, "1.ª ENTR."), contact = Get(run, "1.º CONT.");
                report.Check(p.Name + ": ENLACE, PRIMERA ENTREGA Y PRIMER CONTACTO DENTRO DE LOS 30 MIN (" + link + " / " + delivery + " / " + contact + ")",
                    link > 0 && link <= 1080 && delivery > link && delivery <= 1380 && contact > link && contact <= 1500);
                report.Check(p.Name + ": HITOS DE APERTURA DENTRO DE SU VENTANA" + late, windows);
                report.Check(p.Name + ": PRIMERA TENSIÓN SIN CAÍDAS (AUT.MIN " + F(run.MinAutonomy30) + " D, BAJAS " + F(run.Casualties30) + ")",
                    run.Falls30 == 0 && run.MinAutonomy30 > 0 && run.MinAutonomy30 < 1 && run.Casualties30 >= 1);
                report.Check(p.Name + ": PLAN EN VIGOR DESDE EL ENLACE Y RELEVO A LAS 12 H", run.Stages == "RESERVA@" + link + ",RELEVO@" + (link + 720));
            }

            long l0 = Get(runs[0], "ENLACE"), l1 = Get(runs[1], "ENLACE"), l2 = Get(runs[2], "ENLACE");
            report.Check("RITMO: EL MANDO ATENTO ENLAZA ANTES Y EL PAUSADO NO QUEDA MÁS DE 2 MIN ATRÁS (" + l0 + " / " + l1 + " / " + l2 + ")", l0 <= l1 && l1 <= l2 && l2 - l0 <= 120);
            report.Check("RITMO: ÓRDENES POR MINUTO " + F(runs[0].Orders30 / 30.0) + " / " + F(runs[1].Orders30 / 30.0) + " / " + F(runs[2].Orders30 / 30.0) + " (TOPE 20)",
                runs[0].Orders30 > runs[1].Orders30 && runs[1].Orders30 > runs[2].Orders30 && runs[0].Orders30 <= 20 * 30 && runs[2].Orders30 >= 4 * 30);
            report.Check("RITMO: ARRANQUE MANUAL (PRIMER CICLO EN EL PRIMER MINUTO, PRIMERA CAJA ANTES DE 2 MIN, PRIMERA LÍNEA ANTES DE 6 MIN)",
                runs.TrueForAll(r => Get(r, "1.º CICLO") >= 0 && Get(r, "1.º CICLO") <= 60 && Get(r, "1.ª CAJA") <= 120 && Get(r, "1.ª LÍNEA") <= 360));

            // Control: el mismo mando sin el apoyo de la reserva.
            EarlyRun control = EarlyOpening(seed, profiles[0], 1800, true);
            Line("SIN PLAN DE APERTURA: AUT.MIN " + F(control.MinAutonomy30) + " D · NO ATENDIDO " + F(control.Unmet30) + " · CAÍDAS " + F(control.Falls30) + " · BAJAS " + F(control.Casualties30));
            report.Check("SIN EL PLAN LOS PUESTOS SE QUEDAN SIN EXISTENCIAS ANTES DE LOS 30 MIN (AUT.MIN " + F(control.MinAutonomy30) + " FRENTE A " + F(runs[0].MinAutonomy30) + ")",
                control.MinAutonomy30 < runs[0].MinAutonomy30 && control.MinAutonomy30 <= 0.05);

            EarlyFullPlan(report, seed, profiles[0], plan);
        }

        private static long Get(EarlyRun run, string abbr)
        {
            long v;
            return run.Milestones.TryGetValue(abbr, out v) ? v : -1;
        }

        /// <summary>Plan completo hasta la responsabilidad plena, con una gemela guardada y cargada en el relevo parcial.</summary>
        private static void EarlyFullPlan(Report report, ulong seed, EarlyProfile profile, OpeningCatalog plan)
        {
            GameManager op = Program.CreateGame(seed);
            GameManager twin = Program.CreateGame(seed);
            op.Start();
            twin.Start();
            var ops = new Dictionary<GameManager, IndustryOperator>();
            var ledgers = new Dictionary<GameManager, Phase3Ledger>();
            foreach (GameManager g in new[] { op, twin })
            {
                IndustryOperator o = Phase2Operator(true);
                o.ManualBatch = profile.Batch;
                ops[g] = o;
                ledgers[g] = new Phase3Ledger();
            }

            int tps = op.Config.TicksPerSecond;
            long origin = op.Context.Calendar.Start.TotalSeconds / 60;
            var entered = new List<KeyValuePair<int, long>>();
            int lastStage = -1;
            bool reserveSupport = false, reliefSupport = false, looseFirst = false, looseSeen = false;
            bool reloaded = false, reloadMatches = false, supportAfterLoad = false;
            string reloadState = "SIN CARGA";
            int end = -1;
            for (int minute = 1; minute <= 6000 && (end < 0 || minute <= end); minute++)
            {
                foreach (GameManager g in new[] { op, twin })
                {
                    if (minute % profile.Period == 1) ops[g].Decide(g);
                    if (minute % profile.Period == 0 || minute % 20 == 0) EarlyLogistics(g, minute, ledgers[g]);
                    g.Step(tps);
                }

                OpeningState s = op.Context.Services.Get<OpeningState>();
                if (s.Stage != lastStage)
                {
                    lastStage = s.Stage;
                    entered.Add(new KeyValuePair<int, long>(s.Stage, minute));
                    if (s.Concluded) end = minute + 30;
                }

                if (s.Stage == 0 && !reserveSupport)
                {
                    reserveSupport = op.Context.Modifiers.HasSource(OpeningState.Source) && Math.Abs(s.SupportOn(StatKeys.OutpostUpkeep) + 0.6) < 1e-9
                        && Math.Abs(s.SupportOn(StatKeys.CombatThreat) + 0.35) < 1e-9;
                }

                if (s.Stage == 1 && !reliefSupport) reliefSupport = Math.Abs(s.SupportOn(StatKeys.OutpostUpkeep) + 0.4) < 1e-9;
                if (!looseSeen)
                {
                    foreach (Logistics.Convoys.Convoy c in op.Context.Services.Get<Logistics.Convoys.ConvoyState>().Convoys)
                    {
                        if (c.Cargo.Count == 0) continue;
                        looseSeen = true;
                        Retaguardia.Economy.EconomyState eco = op.Context.Services.Get<Retaguardia.Economy.EconomyState>();
                        looseFirst = c.Cargo.TrueForAll(l => eco.Catalog[l.Item].Category == Retaguardia.Data.Items.ItemCategory.Supply);
                        Line("PRIMER CONVOY (MIN " + minute + "): " + string.Join(", ", c.Cargo.ConvertAll(l => eco.Catalog[l.Item].Name + " " + F(l.Amount))));
                        break;
                    }
                }

                // Gemela guardada y cargada a los 10 minutos del relevo parcial.
                OpeningState ts = twin.Context.Services.Get<OpeningState>();
                if (!reloaded && ts.Stage == 1 && ts.Now >= ts.StageSince + 10)
                {
                    reloaded = true;
                    var saves = new SaveSystem.SaveGameService(new SaveSystem.MemorySaveStorage(), new SaveSystem.SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveSystem.SaveReason.Manual);
                    SaveSystem.LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    bool loaded = load.Status == SaveSystem.LoadStatus.Loaded && load.Warnings.Count == 0;
                    reloadMatches = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    if (loaded)
                    {
                        OpeningState ls = load.Game.Context.Services.Get<OpeningState>();
                        supportAfterLoad = ls.Stage == 1 && ls.LinkedAt == ts.LinkedAt && ls.MilestonesReached == ts.MilestonesReached
                            && load.Game.Context.Modifiers.HasSource(OpeningState.Source) && Math.Abs(ls.SupportOn(StatKeys.OutpostUpkeep) + 0.4) < 1e-9;
                        reloadState = "MIN " + minute + " · FASE " + ls.Current.Name + " · HITOS " + ls.MilestonesReached + " · " + (reloadMatches ? "HUELLA IGUAL" : "HUELLA DISTINTA");
                        ops[load.Game] = ops[twin];
                        ledgers[load.Game] = ledgers[twin];
                        ops.Remove(twin);
                        ledgers.Remove(twin);
                        twin.Dispose();
                        twin = load.Game;
                    }
                    else
                    {
                        reloadState = "CARGA " + load.Status + " " + string.Join(" | ", load.Warnings);
                    }
                }
            }

            OpeningState fs = op.Context.Services.Get<OpeningState>();
            long link = fs.LinkedAt - origin;
            var seq = new System.Text.StringBuilder();
            bool atDue = entered.Count == plan.Stages.Count;
            for (int i = 0; i < entered.Count; i++)
            {
                OpeningDefinition d = entered[i].Key >= 0 ? plan.Stages[entered[i].Key] : null;
                seq.Append(i > 0 ? ", " : string.Empty).Append(d != null ? d.Abbreviation : "—").Append('@').Append(entered[i].Value);
                atDue &= d != null && entered[i].Key == i && entered[i].Value == link + d.After;
            }

            int notices = 0, stageParts = 0;
            foreach (KeyValuePair<long, string> j in fs.Journal)
            {
                if (j.Value.StartsWith("AVISO DEL PLAN DE APERTURA", StringComparison.Ordinal)) notices++;
                else stageParts++;
            }

            Line("PLAN COMPLETO: ENLACE " + link + " · FASES " + seq + " · PARTES " + stageParts + " · AVISOS " + notices + " · HITOS " + fs.MilestonesReached + "/" + plan.Milestones.Count
                + " · CAÍDAS " + F(op.Context.Counters.Get("cmb.sector.falls")) + " · NO ATENDIDO " + F(op.Context.Counters.Get("log.outposts.unmet")));
            Line("GEMELA: " + reloadState);
            report.Check("PLAN: CUATRO FASES EN ORDEN, CADA UNA A SU MINUTO DESDE EL ENLACE (" + seq + ")", atDue && fs.Concluded);
            report.Check("PLAN: APOYO −60 %/−35 % EN LA RESERVA, −40 % EN EL RELEVO Y RETIRADO CON LA RESPONSABILIDAD PLENA",
                reserveSupport && reliefSupport && !op.Context.Modifiers.HasSource(OpeningState.Source) && fs.SupportOn(StatKeys.OutpostUpkeep) == 0);
            report.Check("PLAN: PARTE DEL ALTO MANDO EN CADA FASE Y AVISO PREVIO DE LAS SIGUIENTES (" + stageParts + " PARTES, " + notices + " AVISOS)",
                stageParts >= plan.Stages.Count && notices >= plan.Stages.Count - 1 && op.Context.Counters.Get(OpeningCounters.Stages) == plan.Stages.Count);
            report.Check("PLAN: TODOS LOS HITOS DE APERTURA ANOTADOS", fs.MilestonesReached == plan.Milestones.Count);
            report.Check("PRIMER CONVOY CON CAJAS SUELTAS DEL POLVORÍN (SIN MUELLE DE EXPEDICIÓN)", looseSeen && looseFirst);
            report.Check("GEMELA GUARDADA Y CARGADA EN EL RELEVO: MISMA HUELLA, MISMA FASE Y APOYO REAPLICADO", reloaded && reloadMatches && supportAfterLoad);
            report.Check("GEMELA: MISMA HUELLA AL CONCLUIR EL PLAN", twin.ComputeStateHash() == op.ComputeStateHash() && twin.Context.Services.Get<OpeningState>().Concluded);
            op.Dispose();
            twin.Dispose();
        }

        /// <summary>Partida desde el inicio con el perfil dado hasta el minuto indicado (transcurrido desde el inicio).</summary>
        private static EarlyRun EarlyOpening(ulong seed, EarlyProfile profile, int minutes, bool noPlan)
        {
            var run = new EarlyRun();
            GameManager g = Program.CreateGame(seed);
            g.Start();
            IndustryOperator ops = Phase2Operator(true);
            ops.ManualBatch = profile.Batch;
            var ledger = new Phase3Ledger();
            int tps = g.Config.TicksPerSecond;
            OpeningState opening = g.Context.Services.Get<OpeningState>();
            GameCatalog catalog = g.Context.Services.Get<GameCatalog>();
            OutpostState outposts = g.Context.Services.Get<OutpostState>();
            long origin = g.Context.Calendar.Start.TotalSeconds / 60;
            int lastStage = -1;
            var stages = new System.Text.StringBuilder();
            for (int minute = 1; minute <= minutes; minute++)
            {
                if (minute % profile.Period == 1) ops.Decide(g);
                if (minute % profile.Period == 0 || minute % 20 == 0) EarlyLogistics(g, minute, ledger);
                g.Step(tps);
                if (noPlan) g.Context.Modifiers.ClearSource(OpeningState.Source);
                if (minute == 600) run.Orders10 = g.Commands.ExecutedCount;
                if (opening.Stage != lastStage)
                {
                    lastStage = opening.Stage;
                    stages.Append(stages.Length > 0 ? "," : string.Empty).Append(opening.Current.Abbreviation).Append('@').Append(minute);
                }

                if (outposts.Initialized && minute % 10 == 0)
                {
                    foreach (SectorDefinition sec in catalog.Sectors) run.MinAutonomy30 = Math.Min(run.MinAutonomy30, outposts.AutonomyOf(sec));
                }
            }

            for (int i = 0; i < opening.Plan.Milestones.Count; i++)
            {
                long at = opening.ReachedAt(i);
                run.Milestones[opening.Plan.Milestones[i].Abbreviation] = at < 0 ? -1 : at - origin;
            }

            run.Orders30 = g.Commands.ExecutedCount;
            run.Boxes30 = g.Context.Counters.Get(ProductionCounters.Boxes);
            run.Falls30 = g.Context.Counters.Get("cmb.sector.falls");
            run.Unmet30 = g.Context.Counters.Get("log.outposts.unmet");
            run.Casualties30 = g.Context.Counters.Get("cmb.kia") + g.Context.Counters.Get("cmb.wia");
            run.LinkedAt = opening.Linked ? opening.LinkedAt - origin : -1;
            run.Stages = stages.ToString();
            g.Dispose();
            return run;
        }

        /// <summary>Logística del mando en la apertura: cisterna al autorizarse el gasóleo, despacho rápido cada 20 min hasta la Jefatura, luego delegación.</summary>
        private static void EarlyLogistics(GameManager g, int minute, Phase3Ledger ledger)
        {
            SimulationContext context = g.Context;
            UnlockState unlocks = context.Services.Get<UnlockState>();
            if (!ledger.TankerOrdered && unlocks.IsUnlocked("unl.lines.diesel"))
            {
                Logistics.Fleet.FleetState fleet = context.Services.Get<Logistics.Fleet.FleetState>();
                VehicleDefinition tanker;
                if (fleet.Catalog.Vehicles.TryGet("veh.tanker", out tanker) && (fleet.Count(tanker) > 0 || System.Linq.Enumerable.Any(fleet.Queue, q => q.Definition == tanker))) ledger.TankerOrdered = true;
                else if (minute % 60 == 30) g.Enqueue(new Logistics.Fleet.OrderVehicleCommand("veh.tanker"));
            }

            if (!ledger.OrdersSet && Logistics.Chain.LogisticsStaffSystem.IsUnlocked(context))
            {
                ledger.OrdersSet = true;
                ledger.HandoverMinute = minute;
                g.Enqueue(new Logistics.Chain.SetStaffDelegationCommand(Logistics.Chain.StaffDelegation.Supply, true));
                g.Enqueue(new Logistics.Chain.SetStaffDelegationCommand(Logistics.Chain.StaffDelegation.Protection, true));
                g.Enqueue(new Logistics.Chain.SetStaffDelegationCommand(Logistics.Chain.StaffDelegation.Means, true));
                return;
            }

            if (!ledger.OrdersSet && minute % 20 == 0) Phase3Quick(g);
        }
    }
}
