using System;
using System.Collections.Generic;
using Retaguardia.Core;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Simulation.Integrity;

namespace Retaguardia.Headless
{
    /// <summary>
    /// Vigilancia de integridad de todo el banco (0.0.89): cada partida que crea un escenario queda bajo inspección horaria
    /// (sistema de integridad) y recibe una inspección final al cerrar su escenario. El banco no pasa con una sola falta.
    /// </summary>
    internal static class IntegrityWatch
    {
        private static readonly List<GameManager> Live = new List<GameManager>();
        private static readonly List<string> Samples = new List<string>();

        public static string Scenario { get; set; } = "ARRANQUE";

        public static int Games { get; private set; }

        public static int Runs { get; private set; }

        public static long Checks { get; private set; }

        public static long Faults { get; private set; }

        public static int FaultyGames { get; private set; }

        public static void Track(GameManager game)
        {
            if (game != null) Live.Add(game);
        }

        /// <summary>Inspección final de las partidas del escenario que termina y suma de sus inspecciones horarias.</summary>
        public static void Close()
        {
            for (int i = 0; i < Live.Count; i++) Finish(Live[i]);
            Live.Clear();
        }

        /// <summary>
        /// Inspección final de una partida que el escenario retira antes de cerrar (0.0.90: campañas cerradas por el
        /// repliegue en la prueba de estrés), y la vigilancia deja de retenerla para que la memoria se pueda liberar.
        /// </summary>
        public static void Release(GameManager game)
        {
            int at = Live.IndexOf(game);
            if (at < 0) return;
            Live.RemoveAt(at);
            Finish(game);
        }

        private static void Finish(GameManager game)
        {
            if (!game.Context.Services.TryGet(out IntegrityState state)) return;
            long minute = (long)(game.CurrentTime.TotalSeconds / 60);
            int faultyBefore = state.FaultyRuns;
            string first = state.FirstFault;
            long firstAt = state.FirstFaultAt;
            IntegrityInspection final = state.Run(game.Context.Services.All, minute);
            Games++;
            Runs += state.Runs;
            Checks += state.TotalChecks;
            Faults += state.TotalFaults;
            if (state.FaultyRuns == 0) return;
            FaultyGames++;
            if (Samples.Count >= 24) return;
            if (faultyBefore > 0) Samples.Add(Scenario + " (MINUTO " + firstAt + "): " + first);
            for (int k = 0; k < final.Findings.Count && k < 4 && Samples.Count < 24; k++) Samples.Add(Scenario + " (CIERRE, MINUTO " + minute + "): " + final.Findings[k]);
        }

        public static void Print(Report report)
        {
            Close();
            Console.WriteLine();
            Console.WriteLine("-- VIGILANCIA DE INTEGRIDAD DEL BANCO --");
            Console.WriteLine("   PARTIDAS " + Games + ", INSPECCIONES " + Runs + ", COMPROBACIONES " + Checks + ", FALTAS " + Faults + " EN " + FaultyGames + " PARTIDAS");
            for (int i = 0; i < Samples.Count; i++) Console.WriteLine("   FALTA: " + Samples[i]);
            report.Check("Vigilancia de integridad: ninguna falta en las " + Runs + " inspecciones de las " + Games + " partidas del banco", Games > 0 && Faults == 0);
        }
    }
}
