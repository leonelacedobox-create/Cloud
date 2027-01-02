using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Combat;
using Retaguardia.Combat.Integrity;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Progression.Doctrine;
using Retaguardia.Progression.Prestige;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>Jornada 10 (hora 4 de juego a X1): fin de la campaña 1 medida sin repliegue.</summary>
        private const int LateC1To = 10 * 1440;

        /// <summary>
        /// Jornada 9 (hora 3.6): fin de la medición de cada campaña 2 y de su control. Los cortes siguen en la jornada 7;
        /// desde 0.0.95 la campaña 1 sostiene la planta y puede culminar hasta la jornada 9, y la campaña 2 ha de poder
        /// alcanzar ese máximo media jornada antes dentro de la medición.
        /// </summary>
        private const int LateC2To = 9 * 1440;

        /// <summary>Jornadas de corte de la comparación.</summary>
        private static readonly int[] LateCuts = { 1, 3, 5, 7 };

        /// <summary>
        /// Plan del mando que invierte en el árbol: acopio y cadencia normalizada para la industria, acopio de gasóleo e
        /// instrucción de centinelas al abrir; el segundo rango de cadencia y la puntería cuando el archivo los cubre.
        /// Gasta 15 de los expedientes del primer repliegue en el primer minuto: el peor caso frente a conservarlos.
        /// </summary>
        private static readonly string[] LateTree = { "tre.ind.stock", "tre.ind.lines", "tre.log.fuel", "tre.fre.watch", "tre.ind.lines", "tre.fre.marksmanship" };

        /// <summary>Medición de una campaña de la fase tardía.</summary>
        private sealed class LateRun
        {
            public LateRun(string name) => Name = name;

            public string Name { get; }

            public readonly Dictionary<int, double> Rounds = new Dictionary<int, double>();
            public readonly Dictionary<int, double> Valuation = new Dictionary<int, double>();
            public readonly Dictionary<int, double> Falls = new Dictionary<int, double>();
            public readonly Dictionary<int, string> Sectors = new Dictionary<int, string>();

            /// <summary>Minuto en que la valoración alcanzó la referencia (el máximo de la campaña 1).</summary>
            public long ReachAt = -1;

            public long FirstAdoptAt = -1;
            public readonly List<string> Adopted = new List<string>();
            public int Spent;
            public double ScrapAt30 = -1;

            /// <summary>Expedientes en archivo al cerrar el primer minuto (lo ganado en el repliegue y lo redactado por la oficina).</summary>
            public double ArchiveAt1 = -1;

            public string Row(int day)
            {
                return Name + " D" + day + ": " + F(Rounds[day]) + " CARTUCHOS · VALORACIÓN " + F(Valuation[day]) + " · " + F(Falls[day]) + " CAÍDAS · " + Sectors[day];
            }
        }

        /// <summary>
        /// Fase tardía y primer repliegue (0.0.88): la campaña 1 de la fase media con su mando completo hasta que el Alto Mando
        /// recomienda el repliegue. Ahí se ejecuta dos veces: una campaña 2 que conserva los expedientes y otra que invierte en
        /// el árbol desde el primer minuto, y se comparan con una primera campaña con la misma semilla que la campaña 2. La
        /// campaña 1 sigue sin replegarse hasta la jornada 10 para medir lo que cuesta no hacerlo.
        /// </summary>
        private static void LatePhase(Report report, ulong seed)
        {
            GameManager g1 = Program.CreateGame(seed);
            g1.Start();
            var c1 = new LateRun("CAMPAÑA 1");
            IndustryOperator ops1 = MidOperator(true, -1);
            var ledger1 = new Phase3Ledger();
            PrestigeState p1 = g1.Context.Services.Get<PrestigeState>();
            int tps = g1.Config.TicksPerSecond;
            long authAt = -1, culmAt = -1;
            int earnedAtAuth = -1, earnedAtCulm = -1, peakEarned = -1, culmLogs = -1;
            double peak = 0, archived = 0, topShare = 0;
            long peakAt = -1;
            string topMerit = string.Empty, authText = string.Empty, culmText = string.Empty;
            GameManager hold = null, tree = null;
            for (int minute = 1; minute <= LateC1To; minute++)
            {
                if (minute % 5 == 1) ops1.Decide(g1);
                if (minute % 5 == 0 || minute % 20 == 0) EarlyLogistics(g1, minute, ledger1);
                g1.Step(tps);
                if (authAt < 0 && p1.Announced)
                {
                    authAt = p1.Now;
                    earnedAtAuth = p1.Earned;
                    authText = g1.Log.FindLatestContaining("EL ALTO MANDO AUTORIZA EL REPLIEGUE").Message ?? string.Empty;
                }

                if (hold == null && (p1.Culminated || minute == LateC1To))
                {
                    culmAt = p1.Culminated ? p1.CulminatedAt : -1;
                    earnedAtCulm = p1.Earned;
                    peak = p1.Peak;
                    peakAt = p1.PeakAt;
                    peakEarned = p1.PeakEarned;
                    culmLogs = Count(g1, "PUNTO CULMINANTE DE LA CAMPAÑA 1 REBASADO");
                    culmText = g1.Log.FindLatestContaining("PUNTO CULMINANTE DE LA CAMPAÑA 1 REBASADO").Message ?? string.Empty;
                    double merits = 0;
                    foreach (MeritScore s in p1.Scores)
                    {
                        if (s.Score > 0) merits += s.Score;
                    }

                    foreach (MeritScore s in p1.Scores)
                    {
                        if (s.Score <= 0 || merits <= 0 || s.Score / merits <= topShare) continue;
                        topShare = s.Score / merits;
                        topMerit = s.Name;
                    }

                    g1.Enqueue(new RequestRegroupCommand());
                    g1.Step(1);
                    RegroupOutcome oh = RegroupService.Execute(g1, cfg => Program.CreateGameUnstarted(cfg));
                    RegroupOutcome ot = RegroupService.Execute(g1, cfg => Program.CreateGameUnstarted(cfg));
                    hold = oh.Executed ? oh.Game : null;
                    tree = ot.Executed ? ot.Game : null;
                    if (hold == null || tree == null)
                    {
                        report.Check("REPLIEGUE EJECUTADO (" + oh.Detail + " / " + ot.Detail + ")", false);
                        hold?.Dispose();
                        tree?.Dispose();
                        g1.Dispose();
                        return;
                    }
                }

                if (minute % 1440 == 0) LateCut(g1, c1, minute / 1440);
            }

            double val10 = p1.Valuation, falls10 = g1.Context.Counters.Get(CombatCounters.SectorFalls), peak10 = p1.Peak;
            g1.Dispose();

            ulong seed2 = hold.Config.Seed;
            GameManager control = Program.CreateGameUnstarted(Program.Config(seed2));
            control.Start();
            var rh = new LateRun("ARCHIVO");
            var rt = new LateRun("ÁRBOL");
            var rc = new LateRun("CONTROL");
            LateCampaign(hold, rh, false, peak);
            LateCampaign(tree, rt, true, peak);
            LateCampaign(control, rc, false, peak);
            archived = rh.ArchiveAt1;
            hold.Dispose();
            tree.Dispose();
            control.Dispose();

            Line("CAMPAÑA 1 (SEMILLA " + seed + "): AUTORIZADO " + PrestigeState.Clock(authAt) + " CON " + earnedAtAuth + " EXD · MÁXIMO " + F(peak) + " A LAS "
                 + PrestigeState.Clock(peakAt) + " · PUNTO CULMINANTE " + PrestigeState.Clock(culmAt) + " CON " + earnedAtCulm + " EXD · " + F(archived)
                 + " EXD EN ARCHIVO TRAS EL REPLIEGUE · MAYOR MÉRITO " + topMerit + " " + F(topShare * 100) + " %");
            Line("SIN REPLIEGUE, JORNADA 10: VALORACIÓN " + F(val10) + " · " + F(falls10) + " SECTORES PERDIDOS");
            Line("AVISO: " + culmText);
            foreach (LateRun r in new[] { c1, rc, rh, rt })
            {
                foreach (int day in LateCuts)
                {
                    if (r.Rounds.ContainsKey(day)) Line(r.Row(day));
                }
            }

            Line("ÁRBOL: " + string.Join(", ", rt.Adopted) + " · " + rt.Spent + " EXD INVERTIDOS · PRIMERA ADOPCIÓN MIN " + rt.FirstAdoptAt + " · CHATARRA MIN 30 "
                 + F(rt.ScrapAt30) + " (ARCHIVO " + F(rh.ScrapAt30) + ")");
            Line("MÁXIMO DE LA CAMPAÑA 1 ALCANZADO: CAMPAÑA 1 " + PrestigeState.Clock(peakAt) + " · ARCHIVO " + PrestigeState.Clock(rh.ReachAt) + " · ÁRBOL "
                 + PrestigeState.Clock(rt.ReachAt) + " · CONTROL " + PrestigeState.Clock(rc.ReachAt));

            report.Check("JUSTO: EL ALTO MANDO AUTORIZA EL REPLIEGUE AL CERRAR LA JORNADA 5 (HORA 2) CON 8 A 16 EXPEDIENTES (" + PrestigeState.Clock(authAt) + ", "
                         + earnedAtAuth + ")", authAt >= 7200 && authAt <= 7260 && earnedAtAuth >= 8 && earnedAtAuth <= 16);
            report.Check("JUSTO: EL AVISO DE AUTORIZACIÓN ANTICIPA EL ARCHIVO Y LA BONIFICACIÓN TRAS EL REPLIEGUE", authText.Contains("TRAS EL REPLIEGUE: ") && authText.Contains("CADENCIA DE LAS LÍNEAS +"));
            report.Check("JUSTO: LA VALORACIÓN PREMIA LA CAMPAÑA ENTERA, NINGÚN MÉRITO PASA DEL 50 % (" + topMerit + " " + F(topShare * 100) + " %)", topShare > 0 && topShare <= 0.5);
            report.Check("JUSTO: EL AVISO LLEGA A TIEMPO, AL REPLEGARSE SE PIERDEN COMO MUCHO 3 EXPEDIENTES SOBRE EL MÁXIMO (" + peakEarned + " → " + earnedAtCulm + ")",
                         peakEarned - earnedAtCulm <= 3 && earnedAtCulm >= earnedAtAuth - 2);
            report.Check("JUSTO: EL PRIMER REPLIEGUE ARCHIVA DE 15 A 30 EXPEDIENTES ENTRE VALORACIÓN Y GRADOS DE LOS HITOS DEL MANDO (" + F(archived) + ")", archived >= 15 && archived <= 30);
            double forecast = Forecast(culmText);
            report.Check("JUSTO: EL PRONÓSTICO DEL AVISO ES EXACTO, LA CAMPAÑA 2 ABRE CON LOS EXPEDIENTES ANUNCIADOS (" + F(forecast) + " PREVISTOS, " + F(archived) + " EN ARCHIVO)",
                         forecast > 0 && Math.Abs(forecast - archived) < 0.5 && culmText.Contains("DE HITOS DEL MANDO"));
            report.Check("NECESARIO: LA VALORACIÓN DE LA CAMPAÑA 1 CULMINA ENTRE LAS JORNADAS 5 Y 9 (" + PrestigeState.Clock(peakAt) + ")", peakAt >= 7200 && peakAt <= 9 * 1440);
            report.Check("NECESARIO: EL ALTO MANDO RECOMIENDA EL REPLIEGUE UNA SOLA VEZ ANTES DE LA JORNADA 10 (" + PrestigeState.Clock(culmAt) + ", " + culmLogs + " AVISO)",
                         culmAt > peakAt && culmAt < LateC1To && culmLogs == 1 && culmText.Contains("EL ALTO MANDO RECOMIENDA EL REPLIEGUE ESTRATÉGICO"));
            // 0.0.91: la 12.7 gasta la mitad contra masas y el frente se sostiene más; sin repliegue la campaña se estanca bajo el
            // máximo en lugar de caer un expediente. Lo que se verifica es que no lo recupera y pierde sectores.
            report.Check("NECESARIO: SIN REPLIEGUE LA CAMPAÑA 1 NO RECUPERA SU MÁXIMO: A LA JORNADA 10 SIGUE BAJO EL PUNTO CULMINANTE CON SECTORES PERDIDOS (" + F(val10)
                         + " FRENTE A " + F(peak) + ", " + F(falls10) + " CAÍDAS)", Math.Abs(peak10 - peak) < 1e-9 && val10 < peak - 1e-9 && falls10 >= 1);
            report.Check("GRATIFICANTE: LA JUNTA DE DOCTRINA SE REÚNE EN EL PRIMER MINUTO DE LA CAMPAÑA 2 Y EL ACOPIO LLEGA EN EL ACTO (MIN " + rt.FirstAdoptAt + ", CHATARRA "
                         + F(rt.ScrapAt30) + " FRENTE A " + F(rh.ScrapAt30) + ")", rt.FirstAdoptAt >= 0 && rt.FirstAdoptAt <= 10 && rt.ScrapAt30 >= rh.ScrapAt30 + 100);
            report.Check("GRATIFICANTE: CON EL ARCHIVO LA CAMPAÑA 2 FABRICA AL MENOS UN 20 % MÁS QUE UNA PRIMERA CAMPAÑA EN LAS JORNADAS 5 Y 7 ("
                         + Pct(rh.Rounds[5], rc.Rounds[5]) + ", " + Pct(rh.Rounds[7], rc.Rounds[7]) + ")",
                         rh.Rounds[5] >= 1.2 * rc.Rounds[5] && rh.Rounds[7] >= 1.2 * rc.Rounds[7]);
            report.Check("GRATIFICANTE: LA CAMPAÑA 2 ALCANZA EL MÁXIMO DE LA CAMPAÑA 1 MEDIA JORNADA ANTES (" + PrestigeState.Clock(peakAt) + "; ARCHIVO "
                         + PrestigeState.Clock(rh.ReachAt) + ", ÁRBOL " + PrestigeState.Clock(rt.ReachAt) + ")",
                         rh.ReachAt >= 0 && rh.ReachAt <= peakAt - 720 && rt.ReachAt >= 0 && rt.ReachAt <= peakAt - 720);
            report.Check("GRATIFICANTE: A LA JORNADA 7 LA CAMPAÑA 2 VALE 2 EXPEDIENTES MÁS QUE UNA PRIMERA CAMPAÑA SIN PERDER MÁS SECTORES (ARCHIVO "
                         + F(rh.Valuation[7]) + ", ÁRBOL " + F(rt.Valuation[7]) + ", CONTROL " + F(rc.Valuation[7]) + ")",
                         rh.Valuation[7] >= rc.Valuation[7] + 2 && rt.Valuation[7] >= rc.Valuation[7] + 2 && rh.Falls[7] <= rc.Falls[7] && rt.Falls[7] <= rc.Falls[7]);
            // 0.0.91: la trampa se mide en la valoración, que es lo que el repliegue archiva; la fabricación, con margen propio.
            report.Check("GRATIFICANTE: INVERTIR EN EL ÁRBOL NO ES UNA TRAMPA: A LA JORNADA 7 VALE AL MENOS EL 90 % QUE EL ARCHIVO Y FABRICA AL MENOS EL 80 % ("
                         + Pct(rt.Valuation[7], rh.Valuation[7]) + ", " + Pct(rt.Rounds[7], rh.Rounds[7]) + ")",
                         rt.Valuation[7] >= 0.9 * rh.Valuation[7] && rt.Rounds[7] >= 0.8 * rh.Rounds[7]);
        }

        /// <summary>
        /// Una campaña 2 (o su control) con el mismo mando de la fase media: hasta el último corte si ya alcanzó el máximo
        /// de la campaña 1, y si no hasta la jornada 9.
        /// </summary>
        private static void LateCampaign(GameManager g, LateRun run, bool invest, double target)
        {
            if (!g.IsRunning) g.Start();
            IndustryOperator ops = MidOperator(true, -1);
            var ledger = new Phase3Ledger();
            PrestigeState p = g.Context.Services.Get<PrestigeState>();
            DoctrineTreeState treeState = g.Context.Services.Get<DoctrineTreeState>();
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            ItemId scrap = eco.Catalog.Require(ItemKeys.Scrap);
            int tps = g.Config.TicksPerSecond;
            int step = 0;
            for (int minute = 1; minute <= LateC2To; minute++)
            {
                if (minute % 5 == 1) ops.Decide(g);
                if (minute % 5 == 0 || minute % 20 == 0) EarlyLogistics(g, minute, ledger);
                if (invest && step < LateTree.Length && treeState.Open && (minute <= 10 || minute % 10 == 0))
                {
                    DoctrineTreeNode n = treeState.Find(LateTree[step]);
                    if (treeState.StatusOf(n) == DoctrineTreeStatus.Available)
                    {
                        run.Spent += n.NextCost;
                        g.Enqueue(new AdoptDoctrineNodeCommand(n.Id));
                        run.Adopted.Add(n.Id.Replace("tre.", string.Empty) + " R" + (n.Rank + 1) + " MIN " + minute);
                        if (run.FirstAdoptAt < 0) run.FirstAdoptAt = minute;
                        step++;
                    }
                }

                g.Step(tps);
                if (minute == 1) run.ArchiveAt1 = p.Held + run.Spent;
                if (minute == 30) run.ScrapAt30 = eco.Base.Get(scrap);
                if (run.ReachAt < 0 && minute % 60 == 0 && p.Valuation >= target - 1e-9) run.ReachAt = minute;
                if (minute % 1440 == 0) LateCut(g, run, minute / 1440);
                if (minute >= LateCuts[LateCuts.Length - 1] * 1440 && run.ReachAt >= 0) break;
            }
        }

        /// <summary>Expedientes que el aviso anuncia tras el repliegue ("TRAS EL REPLIEGUE: N EXPEDIENTES").</summary>
        private static double Forecast(string text)
        {
            const string Mark = "TRAS EL REPLIEGUE: ";
            int at = text.IndexOf(Mark, StringComparison.Ordinal);
            if (at < 0) return -1;
            int end = text.IndexOf(' ', at + Mark.Length);
            return end > 0 && double.TryParse(text.Substring(at + Mark.Length, end - at - Mark.Length), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double v) ? v : -1;
        }

        private static void LateCut(GameManager g, LateRun run, int day)
        {
            if (Array.IndexOf(LateCuts, day) < 0) return;
            PrestigeState p = g.Context.Services.Get<PrestigeState>();
            var sb = new StringBuilder();
            foreach (SectorIntegrity si in g.Context.Services.Get<SectorIntegrityState>().Sectors) sb.Append(si.Callsign).Append('=').Append(MidLetter(si.Status)).Append(' ');
            run.Rounds[day] = g.Context.Counters.Get(ProductionCounters.Rounds);
            run.Valuation[day] = p.Valuation;
            run.Falls[day] = g.Context.Counters.Get(CombatCounters.SectorFalls);
            run.Sectors[day] = sb.ToString().TrimEnd();
        }

        private static string Pct(double value, double reference) => reference > 0 ? (value / reference * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " %" : "—";
    }
}
