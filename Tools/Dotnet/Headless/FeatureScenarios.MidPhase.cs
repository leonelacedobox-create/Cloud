using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Combat.Integrity;
using Retaguardia.Core;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Diagnostics;
using Retaguardia.Industry.Lines;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Progression.Opening;
using Status = Retaguardia.Data.Definitions.SectorStatus;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>Primer minuto de la ventana de fase media: la hora 1 de campaña.</summary>
        private const int MidFrom = 3600;

        /// <summary>Último minuto medido: la hora 3.</summary>
        private const int MidTo = 10800;

        /// <summary>Existencias de pólvora en Base Central por debajo de las cuales las prensas trabajan al día.</summary>
        private const double MidPowderLow = 5;

        /// <summary>Litros de gasóleo en Base Central por debajo de la reserva del mando.</summary>
        private const double MidFuelLow = 60;

        /// <summary>Medición de una fase media.</summary>
        private sealed class MidRun
        {
            public MidRun(string name, int sectors)
            {
                Name = name;
                Worst = new Status[sectors];
                End = new Status[sectors];
            }

            public string Name { get; }

            /// <summary>Peor estado de cada sector entre la hora 1 y la hora 3.</summary>
            public Status[] Worst { get; }

            /// <summary>Estado de cada sector a la hora 3.</summary>
            public Status[] End { get; }

            public string Callsigns = string.Empty;
            public long PlenaAt = -1;
            public double FallsAt1;
            public double Falls;
            public double Unmet;
            public double BoxesAt1;
            public double Boxes;
            public long FirstMaintenance = -1;
            public long FirstBreakdown = -1;
            public int Maintenances;
            public int Breakdowns;
            public int MaintenancesAt1;
            public int BreakdownsAt1;
            public double WearMean;
            public double WearMax;
            public int WearLines;
            public long PowderFirst = -1;
            public string Signals = string.Empty;
            public readonly long[] SignalFirst = { -1, -1, -1, -1, -1 };
            public readonly int[] SignalCount = new int[5];
            public long FuelFirst = -1;
            public int PowderSamples;
            public int FuelSamples;
            public double PowderMin = double.PositiveInfinity;
            public double FuelMin = double.PositiveInfinity;
            public readonly HashSet<string> Targets = new HashSet<string>(StringComparer.Ordinal);
            public readonly List<string> Hours = new List<string>();
            public bool Reloaded;
            public bool ReloadMatches;
            public bool TwinMatches;
            public string ReloadState = "SIN CARGA";

            public int Held
            {
                get
                {
                    int n = 0;
                    for (int i = 0; i < End.Length; i++) if (End[i] != Status.Fallen) n++;
                    return n;
                }
            }

            /// <summary>Gravedad acumulada de la hora 3: verde 0, ámbar 1, rojo 2, caído 3.</summary>
            public int Severity
            {
                get
                {
                    int n = 0;
                    for (int i = 0; i < End.Length; i++) n += (int)End[i];
                    return n;
                }
            }

            /// <summary>Sectores que pasaron por ámbar, rojo o caída entre la hora 1 y la 3.</summary>
            public int Strained
            {
                get
                {
                    int n = 0;
                    for (int i = 0; i < Worst.Length; i++) if (Worst[i] >= Status.Amber) n++;
                    return n;
                }
            }

            public string StatusText(Status[] states)
            {
                var sb = new StringBuilder();
                string[] calls = Callsigns.Split(' ');
                for (int i = 0; i < states.Length; i++) sb.Append(i > 0 ? " " : string.Empty).Append(i < calls.Length ? calls[i] : "?").Append('=').Append(MidLetter(states[i]));
                return sb.ToString();
            }
        }

        /// <summary>
        /// BALANCE DE FASE MEDIA (0.0.87): de la hora 1 a la hora 3 de campaña a x1 (minutos 3600 a 10800 desde el inicio), con
        /// la responsabilidad plena de los seis sectores a partir de la retirada del apoyo de apertura (minuto 4415 con estos mandos). Tres mandos
        /// con la misma logística (despacho rápido hasta la Jefatura y delegación después) y la Dirección de Producción delegada:
        /// COMPLETO (plan industrial con prensa y encartonado de 5.56, mantenimiento por defecto), SIN 5.56 (el plan general sin el
        /// calibre de la carabina) y SIN MANTENIMIENTO (el plan completo con el mantenimiento solo por orden). El mando completo
        /// lleva una gemela guardada y cargada a la hora 2.
        /// </summary>
        private static void MidPhase(Report report, ulong seed)
        {
            MidRun full = MidCampaign(seed, "COMPLETO", true, -1, true);
            MidRun no556 = MidCampaign(seed, "SIN 5.56", false, -1, false);
            MidRun noMaint = MidCampaign(seed, "SIN MANTENIMIENTO", true, 0, false);
            foreach (MidRun r in new[] { full, no556, noMaint })
            {
                foreach (string h in r.Hours) Line(r.Name + " " + h);
                Line(r.Name + ": HORA 3 " + r.StatusText(r.End) + " · PEOR " + r.StatusText(r.Worst) + " · CAÍDAS " + F(r.Falls - r.FallsAt1) + " · NO ATENDIDO " + F(r.Unmet)
                    + " · CAJAS " + F(r.Boxes - r.BoxesAt1) + " EN LAS HORAS 1-3 · PUESTOS ABASTECIDOS " + r.Targets.Count);
                Line(r.Name + ": DESGASTE MEDIO " + F(r.WearMean) + " (MÁX " + F(r.WearMax) + ", " + r.WearLines + " LÍNEAS) · MANTENIMIENTOS " + r.Maintenances + " (1.º MIN " + r.FirstMaintenance
                    + ") · AVERÍAS " + r.Breakdowns + " (1.ª MIN " + r.FirstBreakdown + ") · PÓLVORA 1.º CUELLO MIN " + r.PowderFirst + " (" + r.PowderSamples + " MUESTRAS DE 720 EN LAS HORAS 1-3, EXISTENCIAS MÍN " + F(r.PowderMin)
                    + ") · GASÓLEO 1.º CUELLO MIN " + r.FuelFirst + " (" + r.FuelSamples + " MUESTRAS, EXISTENCIAS MÍN " + F(r.FuelMin) + ")");
            }

            foreach (MidRun r in new[] { full, no556, noMaint })
            {
                Line(r.Name + ": SEÑALES (1.ª MIN / MUESTRAS H1-H3) PÓLV<5 " + r.SignalFirst[0] + "/" + r.SignalCount[0] + " · RAÍZ PÓLV " + r.SignalFirst[1] + "/" + r.SignalCount[1]
                    + " · GASÓL<60 " + r.SignalFirst[2] + "/" + r.SignalCount[2] + " · RAÍZ ENERGÍA " + r.SignalFirst[3] + "/" + r.SignalCount[3] + " · RAÍZ GASÓL/CRUDO " + r.SignalFirst[4] + "/" + r.SignalCount[4]);
            }

            Line("GEMELA: " + full.ReloadState);
            report.Check("COMPLETO: RESPONSABILIDAD PLENA ANTES DE LA HORA 1.5 (PLENA MIN " + full.PlenaAt + ")", full.PlenaAt > MidFrom - 600 && full.PlenaAt < MidFrom + 1800);
            report.Check("COMPLETO: SOSTIENE AL MENOS 4 DE 6 SECTORES HASTA LA HORA 3 (" + full.StatusText(full.End) + ")", full.Held >= 4);
            report.Check("COMPLETO: CON TENSIÓN, AL MENOS 2 SECTORES EN ÁMBAR O PEOR ENTRE LAS HORAS 1 Y 3 (PEOR " + full.StatusText(full.Worst) + ")", full.Strained >= 2);
            report.Check("COMPLETO: GESTIÓN SIMULTÁNEA, CONVOYES A LOS 6 PUESTOS ENTRE LAS HORAS 1 Y 3 (" + full.Targets.Count + ")", full.Targets.Count == 6);
            report.Check("SIN 5.56: SIN EL CALIBRE DE LA CARABINA EL FRENTE TERMINA PEOR (GRAVEDAD " + no556.Severity + " FRENTE A " + full.Severity + ", " + no556.Held + " SECTORES EN PIE)",
                no556.Severity > full.Severity + 2 && no556.Held <= full.Held);
            report.Check("DESGASTE: MANTENIMIENTOS DESDE LA HORA 1 Y PRIMERA AVERÍA ENTRE LAS HORAS 1 Y 3 (MANT. " + full.MaintenancesAt1 + " → " + full.Maintenances + ", 1.ª AVERÍA MIN " + full.FirstBreakdown + ")",
                full.Maintenances - full.MaintenancesAt1 >= 5 && full.FirstBreakdown >= MidFrom - 600 && full.FirstBreakdown <= MidTo);
            report.Check("DESGASTE: DESGASTE MEDIO DE LA MAQUINARIA ENTRE 0.15 Y 0.5 A LA HORA 3 (" + F(full.WearMean) + ")", full.WearMean >= 0.15 && full.WearMean <= 0.5);
            report.Check("DESGASTE: SIN MANTENIMIENTO PREVENTIVO, MÁS AVERÍAS Y MÁS DESGASTE (" + noMaint.Breakdowns + " FRENTE A " + full.Breakdowns + ", " + F(noMaint.WearMean) + " FRENTE A " + F(full.WearMean) + ")",
                noMaint.Breakdowns > full.Breakdowns && noMaint.WearMean > full.WearMean);
            report.Check("PÓLVORA: PRIMER CUELLO DE BOTELLA TRAS LA FASE TEMPRANA Y SOSTENIDO EN LAS HORAS 1 A 3 (MIN " + full.PowderFirst + ", " + full.PowderSamples + " DE 720 MUESTRAS)",
                full.PowderFirst > 1800 && full.PowderFirst <= MidTo && full.PowderSamples >= 72);
            report.Check("COMBUSTIBLE: PRIMER CUELLO DE BOTELLA ENTRE LAS HORAS 1.5 Y 3 (MIN " + full.FuelFirst + ", " + full.FuelSamples + " MUESTRAS)",
                full.FuelFirst >= MidFrom + 1800 && full.FuelFirst <= MidTo && full.FuelSamples >= 36);
            report.Check("GEMELA GUARDADA Y CARGADA A LA HORA 2: MISMA HUELLA AL CARGAR Y A LA HORA 3", full.Reloaded && full.ReloadMatches && full.TwinMatches);
        }

        private static char MidLetter(Status s) => s == Status.Green ? 'V' : s == Status.Amber ? 'A' : s == Status.Red ? 'R' : 'C';

        /// <summary>Plan industrial de la fase media: el plan general hasta el taller, con o sin la prensa y el encartonado de 5.56.</summary>
        private static List<PlannedLine> MidPlan(bool with556)
        {
            List<PlannedLine> plan = IndustryOperator.PlanUpTo(23);
            if (!with556) return plan;
            int at9 = plan.FindIndex(p => p.Recipe == "rec.auto.pack.9mm");
            plan.Insert(at9 + 1, new PlannedLine("line.press", "rec.auto.press.556", 5000));
            plan.Insert(at9 + 2, new PlannedLine("line.pack", "rec.auto.pack.556") { DynamicCap = true });
            return plan;
        }

        private static IndustryOperator MidOperator(bool with556, double maintenancePolicy)
        {
            return new IndustryOperator(MidPlan(with556))
            {
                MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true, Recycle = true, Palletize = true, Reform = true,
                FuelReserve = 60, Delegate = true, MaintenancePolicy = maintenancePolicy, ManualBatch = 1,
            };
        }

        /// <summary>Partida desde el inicio hasta la hora 3 con un mando; con gemela, guardada y cargada a la hora 2.</summary>
        private static MidRun MidCampaign(ulong seed, string name, bool with556, double maintenancePolicy, bool twin)
        {
            GameManager g = Program.CreateGame(seed);
            g.Start();
            GameManager t = null;
            if (twin)
            {
                t = Program.CreateGame(seed);
                t.Start();
            }

            var ops = new Dictionary<GameManager, IndustryOperator> { [g] = MidOperator(with556, maintenancePolicy) };
            var ledgers = new Dictionary<GameManager, Phase3Ledger> { [g] = new Phase3Ledger() };
            if (t != null)
            {
                ops[t] = MidOperator(with556, maintenancePolicy);
                ledgers[t] = new Phase3Ledger();
            }

            GameCatalog catalog = g.Context.Services.Get<GameCatalog>();
            var run = new MidRun(name, catalog.Sectors.Count);
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            ItemId powder = eco.Catalog.Require(ItemKeys.Powder), fuel = eco.Catalog.Require(ItemKeys.Fuel), crude = eco.Catalog.Require(ItemKeys.Crude);
            int tps = g.Config.TicksPerSecond;
            for (int minute = 1; minute <= MidTo; minute++)
            {
                foreach (GameManager x in t != null ? new[] { g, t } : new[] { g })
                {
                    if (minute % 5 == 1) ops[x].Decide(x);
                    if (minute % 5 == 0 || minute % 20 == 0) EarlyLogistics(x, minute, ledgers[x]);
                    x.Step(tps);
                }

                OpeningState opening = g.Context.Services.Get<OpeningState>();
                if (run.PlenaAt < 0 && opening.Concluded) run.PlenaAt = minute;
                if (t != null && !run.Reloaded && minute == 7200)
                {
                    run.Reloaded = true;
                    var saves = new SaveSystem.SaveGameService(new SaveSystem.MemorySaveStorage(), new SaveSystem.SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(t, SaveSystem.SaveReason.Manual);
                    SaveSystem.LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), t.Config);
                    bool loaded = load.Status == SaveSystem.LoadStatus.Loaded && load.Warnings.Count == 0;
                    run.ReloadMatches = loaded && load.Game.ComputeStateHash() == t.ComputeStateHash() && t.ComputeStateHash() == g.ComputeStateHash();
                    if (loaded)
                    {
                        run.ReloadState = "MIN " + minute + " · " + (run.ReloadMatches ? "HUELLA IGUAL" : "HUELLA DISTINTA");
                        ops[load.Game] = ops[t];
                        ledgers[load.Game] = ledgers[t];
                        ops.Remove(t);
                        ledgers.Remove(t);
                        t.Dispose();
                        t = load.Game;
                    }
                    else
                    {
                        run.ReloadState = "CARGA " + load.Status + " " + string.Join(" | ", load.Warnings);
                    }
                }

                if (minute % 10 != 0) continue;
                MidSample(g, run, minute, eco, powder, fuel, crude);
            }

            SectorIntegrityState integrity = g.Context.Services.Get<SectorIntegrityState>();
            var calls = new StringBuilder();
            int s = 0;
            foreach (SectorIntegrity si in integrity.Sectors)
            {
                if (s < run.End.Length) run.End[s] = si.Status;
                calls.Append(s > 0 ? " " : string.Empty).Append(si.Callsign);
                s++;
            }

            run.Callsigns = calls.ToString();
            run.Falls = g.Context.Counters.Get("cmb.sector.falls");
            run.Unmet = g.Context.Counters.Get("log.outposts.unmet");
            run.Boxes = g.Context.Counters.Get(ProductionCounters.Boxes);
            MidWear(g, run);
            if (t != null) run.TwinMatches = t.ComputeStateHash() == g.ComputeStateHash();
            g.Dispose();
            if (t != null) t.Dispose();
            return run;
        }

        /// <summary>Muestra de cada 10 minutos: estados de sector, cuellos de pólvora y combustible, desgaste y destinos de los convoyes.</summary>
        private static void MidSample(GameManager g, MidRun run, int minute, EconomyState eco, ItemId powder, ItemId fuel, ItemId crude)
        {
            bool window = minute >= MidFrom;
            if (minute == MidFrom)
            {
                run.FallsAt1 = g.Context.Counters.Get("cmb.sector.falls");
                run.BoxesAt1 = g.Context.Counters.Get(ProductionCounters.Boxes);
            }

            SectorIntegrityState integrity = g.Context.Services.Get<SectorIntegrityState>();
            int s = 0;
            foreach (SectorIntegrity si in integrity.Sectors)
            {
                if (window && s < run.Worst.Length && si.Status > run.Worst[s]) run.Worst[s] = si.Status;
                s++;
            }

            bool powderLow = eco.Base.Get(powder) < MidPowderLow, fuelLow = eco.Base.Get(fuel) < MidFuelLow;
            bool powderRoot = false, powerRoot = false, fuelRoot = false;
            DiagnosticsState diag;
            if (g.Context.Services.TryGet(out diag))
            {
                foreach (LineDiagnosis d in diag.Lines)
                {
                    if (d.BrakeShare < 0.1) continue;
                    powderRoot |= d.RootItem == powder;
                    powerRoot |= d.Root == RootCause.Power;
                    fuelRoot |= d.RootItem == fuel || d.RootItem == crude;
                }
            }

            bool[] sig = { powderLow, powderRoot, fuelLow, powerRoot, fuelRoot };
            for (int i = 0; i < sig.Length; i++)
            {
                if (!sig[i]) continue;
                if (run.SignalFirst[i] < 0) run.SignalFirst[i] = minute;
                if (window) run.SignalCount[i]++;
            }

            // Cuello de pólvora: el diagnóstico atribuye capacidad frenada a la pólvora. Cuello de combustible: gasóleo o crudo como
            // causa raíz, o el gasóleo de Base Central bajo la reserva. Los cortes de energía y la pólvora baja al arrancar no cuentan.
            bool powderShort = powderRoot, fuelShort = fuelLow || fuelRoot;

            if (powderShort && run.PowderFirst < 0) run.PowderFirst = minute;
            if (fuelShort && run.FuelFirst < 0) run.FuelFirst = minute;
            if (window)
            {
                run.PowderMin = Math.Min(run.PowderMin, eco.Base.Get(powder));
                run.FuelMin = Math.Min(run.FuelMin, eco.Base.Get(fuel));
                if (powderShort) run.PowderSamples++;
                if (fuelShort) run.FuelSamples++;

                ConvoyState convoys = g.Context.Services.Get<ConvoyState>();
                foreach (Convoy c in convoys.Convoys)
                {
                    if (c.Cargo.Count > 0 && c.Target != null && c.Target.Kind == RouteNodeKind.Outpost) run.Targets.Add(c.Target.Id);
                }
            }

            MidWear(g, run);
            if (run.FirstMaintenance < 0 && run.Maintenances > 0) run.FirstMaintenance = minute;
            if (run.FirstBreakdown < 0 && run.Breakdowns > 0) run.FirstBreakdown = minute;
            if (minute == MidFrom)
            {
                run.MaintenancesAt1 = run.Maintenances;
                run.BreakdownsAt1 = run.Breakdowns;
            }

            if (minute % 1800 != 0 || minute < MidFrom) return;
            var sb = new StringBuilder("H").Append(F(minute / 3600.0)).Append(':');
            foreach (SectorIntegrity si in integrity.Sectors) sb.Append(' ').Append(si.Callsign).Append('=').Append(MidLetter(si.Status));
            sb.Append(" · PÓLVORA ").Append(F(eco.Base.Get(powder))).Append(" · GASÓLEO ").Append(F(eco.Base.Get(fuel))).Append(" L · DESGASTE ").Append(F(run.WearMean))
                .Append(" · MANT ").Append(run.Maintenances).Append(" · AVER ").Append(run.Breakdowns).Append(" · CAÍDAS ").Append(F(g.Context.Counters.Get("cmb.sector.falls")));
            run.Hours.Add(sb.ToString());
        }

        private static void MidWear(GameManager g, MidRun run)
        {
            LineState lines = g.Context.Services.Get<LineState>();
            double sum = 0, max = 0;
            int n = 0, bd = 0, mt = 0;
            foreach (ProductionLine l in lines.Lines)
            {
                if (!l.Definition.HasWear) continue;
                n++;
                sum += l.Wear;
                max = Math.Max(max, l.Wear);
                bd += l.Breakdowns;
                mt += l.Maintenances;
            }

            run.WearLines = n;
            run.WearMean = n > 0 ? sum / n : 0;
            run.WearMax = max;
            run.Breakdowns = bd;
            run.Maintenances = mt;
        }
    }
}
