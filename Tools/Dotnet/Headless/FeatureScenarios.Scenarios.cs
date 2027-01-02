using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Retaguardia.Combat;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Threat;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Logistics;
using Retaguardia.Progression.Opening;
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Scenario;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>Jornadas medidas por escenario (hora 2.8 de juego a X1).</summary>
        private const int ScenDays = 7;

        private static readonly int[] ScenCuts = { 1, 3, 5, 7 };

        private sealed class ScenRun
        {
            public ScenRun(ScenarioDefinition s, ulong seed)
            {
                Scenario = s;
                Seed = seed;
            }

            public ScenarioDefinition Scenario { get; }

            public ulong Seed { get; }

            public GameManager Game;
            public readonly Dictionary<int, double> Rounds = new Dictionary<int, double>();
            public readonly Dictionary<int, double> Valuation = new Dictionary<int, double>();
            public readonly Dictionary<int, double> Falls = new Dictionary<int, double>();
            public readonly Dictionary<int, double> Casualties = new Dictionary<int, double>();
            public readonly Dictionary<int, double> Contacts = new Dictionary<int, double>();
            public readonly Dictionary<int, double> Lost = new Dictionary<int, double>();
            public readonly Dictionary<int, int> Fallen = new Dictionary<int, int>();
            public readonly Dictionary<int, string> Sectors = new Dictionary<int, string>();
            public readonly Dictionary<int, string> Stage = new Dictionary<int, string>();
            public double RationsAt0;
            public bool Running = true;

            public string Row(int day)
            {
                return Scenario.Abbreviation + " D" + day + ": " + F(Rounds[day]) + " CARTUCHOS · VALORACIÓN " + F(Valuation[day]) + " · " + F(Falls[day]) + " CAÍDAS · "
                       + F(Casualties[day]) + " BAJAS · " + F(Contacts[day]) + " CONTACTOS · " + F(Lost[day]) + " KG PERDIDOS EN RUTA · " + Stage[day] + " · " + Sectors[day];
            }
        }

        /// <summary>
        /// Escenario de campaña (0.0.95): los tres escenarios con el mismo mando automático de la fase media y tres semillas,
        /// hasta la jornada 7. Comprueba la ventana de elección, los ajustes en vigor (existencias, adelanto de fases, apoyo de
        /// la reserva, valoración), el orden de dificultad y que CRISIS TOTAL siga siendo jugable; después el guardado, un
        /// archivo anterior a 0.0.95, el repliegue con cambio de escenario y la campaña nueva sin legado.
        /// </summary>
        private static void Scenarios(Report report, ulong seed)
        {
            GameCatalog catalog = GameCatalog.LoadDefault();
            ScenarioCatalog plan = catalog.Scenarios;
            ScenarioDefinition std = plan.Find("sce.standard"), dsv = plan.Find("sce.attrition"), crt = plan.Find("sce.crisis");
            Line("CATÁLOGO: " + plan.Scenarios.Count + " ESCENARIOS, " + plan.Rules.Count + " REGLAS");
            report.Check("ESCENARIOS: ESTÁNDAR (GRADO 1, POR DEFECTO, SIN AJUSTES), DESGASTE SEVERO (2) Y CRISIS TOTAL (3); " + plan.Rules.Count + " REGLAS",
                std != null && dsv != null && crt != null && plan.Default == std && std.Effects.Count == 0 && Math.Abs(std.Stock - 1) < 1e-12
                && std.Grade == 1 && dsv.Grade == 2 && crt.Grade == 3 && plan.Rules.Count >= 10);
            if (std == null || dsv == null || crt == null) return;

            ScenSelection(report, seed, crt);
            ScenEffects(report, seed, dsv, crt, catalog);

            // Orden de dificultad y jugabilidad con el mando de referencia.
            var runs = new List<ScenRun>();
            ulong[] seeds = { seed, seed ^ 0x5EED5UL, seed + 77 };
            foreach (ulong sd in seeds)
            {
                foreach (ScenarioDefinition s in plan.Scenarios)
                {
                    var run = new ScenRun(s, sd);
                    GameConfig cfg = Program.Config(sd);
                    cfg.Scenario = s.Id;
                    run.Game = Program.CreateGameUnstarted(cfg);
                    ScenCampaign(run);
                    runs.Add(run);
                    if (sd == seed) foreach (int d in ScenCuts) Line(run.Row(d));
                    else Line(run.Row(ScenDays) + " (SEMILLA " + sd.ToString("X") + ")");
                }
            }

            double Sum(ScenarioDefinition s, Func<ScenRun, double> f)
            {
                double t = 0;
                foreach (ScenRun r in runs) if (r.Scenario == s) t += f(r);
                return t;
            }

            int D = ScenDays;
            double cS = Sum(std, r => r.Contacts[D]), cD = Sum(dsv, r => r.Contacts[D]), cC = Sum(crt, r => r.Contacts[D]);
            double kS = Sum(std, r => r.Casualties[D]), kD = Sum(dsv, r => r.Casualties[D]), kC = Sum(crt, r => r.Casualties[D]);
            double fS = Sum(std, r => r.Falls[D]), fD = Sum(dsv, r => r.Falls[D]), fC = Sum(crt, r => r.Falls[D]);
            double rS = Sum(std, r => r.Rounds[D]), rD = Sum(dsv, r => r.Rounds[D]), rC = Sum(crt, r => r.Rounds[D]);
            double vS = Sum(std, r => r.Valuation[D]), vD = Sum(dsv, r => r.Valuation[D]), vC = Sum(crt, r => r.Valuation[D]);
            report.Check("DIFICULTAD: CONTACTOS Y BAJAS CRECEN CON EL GRADO (CONTACTOS " + F(cS) + " / " + F(cD) + " / " + F(cC) + "; BAJAS " + F(kS) + " / " + F(kD)
                         + " / " + F(kC) + ", TRES SEMILLAS A LA JORNADA 7)", cS < cD && cD < cC && kS < kD && kD < kC);
            report.Check("DIFICULTAD: EL MANDO DE REFERENCIA SOSTIENE ESTÁNDAR SIN CAÍDAS; CRISIS TOTAL CUESTA SECTORES (CAÍDAS " + F(fS) + " / " + F(fD) + " / " + F(fC) + ")",
                fS == 0 && fS <= fD && fD < fC);
            report.Check("DIFICULTAD: LOS ESCENARIOS DUROS FABRICAN MENOS (" + Pct(rD, rS) + " Y " + Pct(rC, rS) + " DE ESTÁNDAR)",
                rD < 0.95 * rS && rC < 0.95 * rS);
            bool playable = true;
            var sb = new StringBuilder();
            foreach (ScenRun r in runs)
            {
                if (r.Scenario != crt) continue;
                ScenRun reference = runs.Find(x => x.Seed == r.Seed && x.Scenario == std);
                sb.Append(r.Fallen[D]).Append(" CAÍDOS, ").Append(Pct(r.Rounds[D], reference.Rounds[D])).Append("; ");
                playable &= r.Running && r.Fallen[D] <= 4 && r.Rounds[D] >= 0.75 * reference.Rounds[D];
            }

            report.Check("JUGABLE: CRISIS TOTAL SIGUE EN MARCHA A LA JORNADA 7 CON SECTORES EN PIE Y AL MENOS EL 75 % DE LA FABRICACIÓN DE ESTÁNDAR ("
                         + sb.ToString().TrimEnd(' ', ';') + ")", playable);
            report.Check("COMPENSACIÓN: SOSTENER DESGASTE SEVERO VALE MÁS EXPEDIENTES QUE ESTÁNDAR (" + F(vS) + " / " + F(vD) + " / " + F(vC)
                         + "); LA VALORACIÓN DE CRISIS TOTAL NO COMPENSA PERDER SECTORES", vD > vS && vC < vD + 1e-9 + 0.25 * vD);

            ScenarioDefinition closing = dsv;
            ScenRun keep = runs.Find(x => x.Seed == seed && x.Scenario == closing);
            ScenRun standard = runs.Find(x => x.Seed == seed && x.Scenario == std);
            ScenPersistence(report, runs.Find(x => x.Seed == seed && x.Scenario == crt).Game, crt, std);
            ScenRegroup(report, keep.Game, dsv, crt);
            ScenNewCampaign(report, standard.Game, crt);
            foreach (ScenRun r in runs) r.Game?.Dispose();
        }

        /// <summary>Ventana de elección: antes del primer ciclo se fija; después, o por segunda vez, no.</summary>
        private static void ScenSelection(Report report, ulong seed, ScenarioDefinition crt)
        {
            GameManager g = Program.CreateGame(seed);
            g.Start();
            ScenarioState s = g.Context.Services.Get<ScenarioState>();
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            ItemId rations = eco.Catalog.Require(ItemKeys.Rations);
            ItemId fuel = eco.Catalog.Require(ItemKeys.Fuel);
            double r0 = eco.Base.Get(rations), f0 = eco.Base.Get(fuel);
            bool open = s.Selectable && !s.Confirmed && s.Current == s.Catalog.Default;
            var pick = new SelectScenarioCommand(crt.Id);
            var again = new SelectScenarioCommand("sce.attrition");
            g.Enqueue(pick);
            g.Enqueue(again);
            g.Step(1);
            double r1 = eco.Base.Get(rations), f1 = eco.Base.Get(fuel);
            bool fixedOk = pick.Result == ScenarioResult.Ok && again.Result == ScenarioResult.Fixed && s.Current == crt && s.Confirmed && !s.Implicit && s.Underway;
            bool stock = Math.Abs(r1 - Math.Floor(r0 * crt.Stock)) <= 1 && f1 <= f0 * crt.Stock + 1e-9 && Math.Abs(s.StockApplied - crt.Stock) < 1e-12;
            bool rules = Math.Abs(g.Context.Modifiers.Factor(StatKeys.PrestigeValuation) - (1 + ScenarioCatalog.EffectOn(crt, StatKeys.PrestigeValuation))) < 1e-9
                         && Math.Abs(g.Context.Modifiers.AdditiveOf(StatKeys.ThreatLead) - 2) < 1e-9;
            int orders = Count(g, "ORDEN DE OPERACIONES: ESCENARIO " + crt.Name);
            g.Step(120);
            orders += 0;
            bool once = Count(g, "ORDEN DE OPERACIONES: ESCENARIO ") == 1 && orders == 1;
            var late = new SelectScenarioCommand("sce.standard");
            g.Enqueue(late);
            g.Step(1);
            Line("ELECCIÓN: " + pick.Detail + " · SEGUNDA: " + again.Detail + " · TARDÍA: " + late.Detail);
            report.Check("ELECCIÓN: ANTES DEL PRIMER CICLO FIJA " + crt.Name + " Y DENIEGA UNA SEGUNDA ELECCIÓN", open && fixedOk && late.Result == ScenarioResult.Fixed);
            report.Check("ELECCIÓN: EXISTENCIAS INICIALES AL " + Pct(crt.Stock, 1) + " (RACIONES " + F(r0) + " → " + F(r1) + ", GASÓLEO " + F(f0) + " → " + F(f1)
                         + ") Y REGLAS EN VIGOR DESDE EL PRIMER CICLO", stock && rules);
            report.Check("ELECCIÓN: LA ORDEN DE OPERACIONES SALE UNA SOLA VEZ POR RADIO AL ABRIR LA CAMPAÑA", once);
            g.Dispose();

            GameManager h = Program.CreateGame(seed);
            h.Start();
            ScenarioState hs = h.Context.Services.Get<ScenarioState>();
            h.Step(1);
            var tardy = new SelectScenarioCommand(crt.Id);
            h.Enqueue(tardy);
            h.Step(1);
            report.Check("SIN ELECCIÓN: EL PRIMER CICLO ABRE LA CAMPAÑA CON " + hs.Catalog.Default.Name + " Y EL ESCENARIO YA NO CAMBIA (" + tardy.Detail + ")",
                hs.Current == hs.Catalog.Default && hs.Confirmed && hs.Implicit && hs.Underway && tardy.Result == ScenarioResult.Underway
                && h.Context.Modifiers.AdditiveOf(StatKeys.ThreatLead) == 0);
            h.Dispose();
        }

        /// <summary>Adelanto de las fases y apoyo de la reserva recortado, comprobados en campañas reales tras el enlace.</summary>
        private static void ScenEffects(Report report, ulong seed, ScenarioDefinition dsv, ScenarioDefinition crt, GameCatalog catalog)
        {
            var text = new StringBuilder();
            bool lead = true, support = true;
            foreach (ScenarioDefinition s in new[] { dsv, crt })
            {
                GameConfig cfg = Program.Config(seed);
                cfg.Scenario = s.Id;
                GameManager g = Program.CreateGameUnstarted(cfg);
                g.Start();
                IndustryOperator ops = MidOperator(true, -1);
                var ledger = new Phase3Ledger();
                ThreatState t = g.Context.Services.Get<ThreatState>();
                OpeningState o = g.Context.Services.Get<OpeningState>();
                int tps = g.Config.TicksPerSecond;
                int expected = (int)Math.Round(ScenarioCatalog.EffectOn(s, StatKeys.ThreatLead));
                double scale = 1 + ScenarioCatalog.EffectOn(s, StatKeys.OpeningSupport);
                bool sawSupport = false;
                for (int minute = 1; minute <= 3 * 1440; minute++)
                {
                    if (minute % 5 == 1) ops.Decide(g);
                    if (minute % 5 == 0 || minute % 20 == 0) EarlyLogistics(g, minute, ledger);
                    g.Step(tps);
                    if (minute % 60 != 0) continue;
                    if (t.Active)
                    {
                        lead &= t.Lead == expected && t.StageDay == t.Day + expected && t.Stage == catalog.StageForDay(t.Day + expected);
                    }

                    if (o.InForce && o.Current != null && o.Current.Effects.Count > 0)
                    {
                        sawSupport = true;
                        double full = OpeningCatalog.EffectOn(o.Current, StatKeys.OutpostUpkeep);
                        support &= Math.Abs(o.SupportOn(StatKeys.OutpostUpkeep) - full * scale) < 1e-9 && Math.Abs(o.SupportScale - scale) < 1e-9;
                    }
                }

                support &= sawSupport;
                text.Append(s.Abbreviation).Append(": ADELANTO ").Append(t.Lead).Append(", FASE ").Append(t.Stage != null ? (t.Stage.Index + 1).ToString() : "—")
                    .Append(" EN LA JORNADA ").Append(t.Day + 1).Append(", APOYO AL ").Append(Pct(o.SupportScale, 1)).Append("; ");
                g.Dispose();
            }

            Line("AJUSTES: " + text.ToString().TrimEnd(' ', ';'));
            report.Check("ADELANTO: CADA FASE DE LA AMENAZA LLEGA 1 Y 2 JORNADAS ANTES EN DESGASTE SEVERO Y CRISIS TOTAL", lead);
            report.Check("APOYO: LA RESERVA DEL ALTO MANDO CUBRE EL 75 % Y EL 50 % DE SU PLAN DE APERTURA", support);
        }

        /// <summary>Guardado de una campaña de CRISIS TOTAL y carga de un archivo anterior a 0.0.95.</summary>
        private static void ScenPersistence(Report report, GameManager g, ScenarioDefinition crt, ScenarioDefinition std)
        {
            JsonObject snapshot = GameSnapshot.Capture(g);
            GameManager twin = Program.CreateGameUnstarted(Program.Config(g.Config.Seed));
            twin.StartFromSnapshot(snapshot);
            ScenarioState a = g.Context.Services.Get<ScenarioState>(), b = twin.Context.Services.Get<ScenarioState>();
            EconomyState ea = g.Context.Services.Get<EconomyState>(), eb = twin.Context.Services.Get<EconomyState>();
            ItemId rations = ea.Catalog.Require(ItemKeys.Rations);
            bool same = twin.ComputeStateHash() == g.ComputeStateHash() && b.Current == crt && b.Confirmed && b.Underway && b.Announced
                        && Math.Abs(b.StockApplied - crt.Stock) < 1e-12 && eb.Base.Get(rations) == ea.Base.Get(rations)
                        && Math.Abs(twin.Context.Modifiers.Factor(StatKeys.PrestigeValuation) - g.Context.Modifiers.Factor(StatKeys.PrestigeValuation)) < 1e-12;
            int tps = g.Config.TicksPerSecond;
            g.Step(60L * tps);
            twin.Step(60L * tps);
            bool continued = twin.ComputeStateHash() == g.ComputeStateHash() && Count(twin, "ORDEN DE OPERACIONES: ESCENARIO ") == 0;
            report.Check("GUARDADO: LA CAMPAÑA DE " + crt.Name + " RECARGA CON SU ESCENARIO, SUS EXISTENCIAS SIN REESCALAR Y LA MISMA HUELLA, Y SIGUE IGUAL UNA HORA",
                same && continued);
            twin.Dispose();

            JsonObject old = GameSnapshot.Capture(g);
            old.GetObject("participants").Remove("prog.scenario");
            GameManager legacy = Program.CreateGameUnstarted(Program.Config(g.Config.Seed));
            RestoreContext ctx = legacy.StartFromSnapshot(old);
            ScenarioState l = legacy.Context.Services.Get<ScenarioState>();
            legacy.Step(1);
            report.Check("ARCHIVO ANTERIOR A 0.0.95: LA CAMPAÑA SIGUE CON " + std.Name + " FIJADO, SIN AJUSTES Y SIN ORDEN DE OPERACIONES NUEVA",
                ctx != null && ctx.Fresh.Contains("prog.scenario") && l.Current == std && l.Confirmed && l.Underway && l.Announced && !l.Selectable
                && Math.Abs(legacy.Context.Modifiers.Factor(StatKeys.PrestigeValuation) - 1) < 1e-12 && Count(legacy, "ORDEN DE OPERACIONES: ESCENARIO ") == 0);
            legacy.Dispose();
        }

        /// <summary>Repliegue: conserva el escenario o abre la campaña siguiente con otro, y la hoja de servicios lo anota.</summary>
        private static void ScenRegroup(Report report, GameManager g, ScenarioDefinition dsv, ScenarioDefinition crt)
        {
            g.Enqueue(new RequestRegroupCommand());
            g.Step(1);
            RegroupOutcome same = RegroupService.Execute(g, cfg => Program.CreateGameUnstarted(cfg));
            RegroupOutcome other = RegroupService.Execute(g, cfg => Program.CreateGameUnstarted(cfg), crt.Id);
            if (!same.Executed || !other.Executed)
            {
                report.Check("REPLIEGUE EJECUTADO (" + same.Detail + " / " + other.Detail + ")", false);
                same.Game?.Dispose();
                other.Game?.Dispose();
                return;
            }

            ScenarioState ss = same.Game.Context.Services.Get<ScenarioState>(), so = other.Game.Context.Services.Get<ScenarioState>();
            PrestigeState po = other.Game.Context.Services.Get<PrestigeState>();
            other.Game.Step(1);
            same.Game.Step(1);
            bool record = po.Records.Count > 0 && po.Records[0].Scenario == dsv.Id && po.Campaign == 2;
            Line("REPLIEGUE: CAMPAÑA " + po.Campaign + " CON " + so.Current.Name + "; HOJA DE SERVICIOS: CAMPAÑA " + po.Records[0].Campaign + " EN " + po.Records[0].Scenario);
            report.Check("REPLIEGUE: LA CAMPAÑA 2 CONSERVA " + dsv.Name + " O SE ABRE CON " + crt.Name + ", FIJADO Y SIN VENTANA DE ELECCIÓN",
                ss.Current == dsv && so.Current == crt && ss.Confirmed && so.Confirmed && !so.Implicit && !so.Selectable
                && Math.Abs(so.StockApplied - crt.Stock) < 1e-12 && Count(other.Game, "ORDEN DE OPERACIONES: ESCENARIO " + crt.Name) == 1);
            report.Check("REPLIEGUE: LA HOJA DE SERVICIOS ANOTA EL ESCENARIO DE LA CAMPAÑA CERRADA (" + dsv.Abbreviation + ")", record);
            same.Game.Dispose();
            other.Game.Dispose();
        }

        /// <summary>Campaña nueva por orden del mando: escenario elegido, semilla nueva y sin legado.</summary>
        private static void ScenNewCampaign(Report report, GameManager g, ScenarioDefinition crt)
        {
            NewCampaignOutcome refused = CampaignService.Execute(g, cfg => Program.CreateGameUnstarted(cfg), "sce.none");
            NewCampaignOutcome outcome = CampaignService.Execute(g, cfg => Program.CreateGameUnstarted(cfg), crt.Id);
            if (!outcome.Executed)
            {
                report.Check("CAMPAÑA NUEVA EJECUTADA (" + outcome.Detail + ")", false);
                return;
            }

            GameManager next = outcome.Game;
            next.Step(1);
            ScenarioState s = next.Context.Services.Get<ScenarioState>();
            PrestigeState p = next.Context.Services.Get<PrestigeState>();
            report.Check("CAMPAÑA NUEVA: SE ABRE CON " + crt.Name + ", SEMILLA NUEVA Y SIN LEGADO (CAMPAÑA " + p.Campaign + ", " + p.Regroups + " REPLIEGUES); UN ESCENARIO DESCONOCIDO SE RECHAZA",
                !refused.Executed && s.Current == crt && s.Confirmed && !s.Selectable && next.Config.Seed != g.Config.Seed && p.Campaign == 1 && p.Regroups == 0
                && p.Records.Count == 0 && Count(g, "CERRADA SIN REPLIEGUE POR ORDEN DEL MANDO") == 1);
            next.Dispose();
        }

        private static void ScenCampaign(ScenRun run)
        {
            GameManager g = run.Game;
            if (!g.IsRunning) g.Start();
            IndustryOperator ops = MidOperator(true, -1);
            var ledger = new Phase3Ledger();
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            run.RationsAt0 = eco.Base.Get(eco.Catalog.Require(ItemKeys.Rations));
            int tps = g.Config.TicksPerSecond;
            for (int minute = 1; minute <= ScenDays * 1440; minute++)
            {
                if (minute % 5 == 1) ops.Decide(g);
                if (minute % 5 == 0 || minute % 20 == 0) EarlyLogistics(g, minute, ledger);
                g.Step(tps);
                if (minute % 1440 == 0) ScenCut(g, run, minute / 1440);
            }

            run.Running = g.State == GameState.Running;
        }

        private static void ScenCut(GameManager g, ScenRun run, int day)
        {
            if (Array.IndexOf(ScenCuts, day) < 0) return;
            PrestigeState p = g.Context.Services.Get<PrestigeState>();
            var sb = new StringBuilder();
            int fallen = 0;
            foreach (SectorIntegrity si in g.Context.Services.Get<SectorIntegrityState>().Sectors)
            {
                sb.Append(si.Callsign).Append('=').Append(MidLetter(si.Status)).Append(' ');
                if (MidLetter(si.Status) == 'C') fallen++;
            }

            run.Rounds[day] = g.Context.Counters.Get(ProductionCounters.Rounds);
            run.Valuation[day] = p.Valuation;
            run.Falls[day] = g.Context.Counters.Get(CombatCounters.SectorFalls);
            run.Casualties[day] = g.Context.Counters.Get(CombatCounters.Killed) + g.Context.Counters.Get(CombatCounters.Wounded);
            run.Contacts[day] = g.Context.Counters.Get(CombatCounters.Contacts);
            run.Lost[day] = g.Context.Counters.Get(LogisticsCounters.ConvoyLostKg);
            run.Fallen[day] = fallen;
            ThreatState t = g.Context.Services.Get<ThreatState>();
            run.Stage[day] = t.Stage != null ? "FASE " + (t.Stage.Index + 1) : "SIN FASE";
            run.Sectors[day] = sb.ToString().TrimEnd();
        }
    }
}
