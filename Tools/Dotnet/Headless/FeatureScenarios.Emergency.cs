using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat.Alerts;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>Jornadas del escenario de respuesta de emergencia.</summary>
        private const int EmDays = 3;

        /// <summary>Cuadros de consola por segundo de tiempo real (velocidad x1: tres cuadros por ciclo).</summary>
        private const int EmFps = 30;

        /// <summary>Minutos que tarda el operador en acusar las alertas pendientes.</summary>
        private const int EmReaction = 6;

        /// <summary>Minuto en que se retira la guarnición de PN (sector en rojo y, sin nadie, su caída).</summary>
        private const int EmStripMinute = 600;

        /// <summary>Minuto en que se retira a la vez la guarnición de otros dos sectores (dos rojos seguidos).</summary>
        private const int EmPairMinute = 2100;

        /// <summary>Minuto de guardado y carga (la consola sigue sobre la partida cargada).</summary>
        private const int EmReloadMinute = 1800;

        /// <summary>Minuto de la ausencia de 12 horas (puesta al día de golpe).</summary>
        private const int EmAbsenceMinute = 2400;

        /// <summary>Referencia independiente de la regla de sacudida (mismas constantes que la consola).</summary>
        private sealed class JoltOracle
        {
            public long Sequence;
            public long Signals;
            public int Fallen;
            public double LastAt = double.NegativeInfinity;
            public Precedence Last = Precedence.Routine;
            public int Jolts, Held, Events, Reports, Alerts, Falls;

            public void Reference(GameManager g)
            {
                Sequence = g.Log.Count > 0 ? g.Log.Latest.Sequence : 0;
                FrontAlertState a = g.Context.Services.Get<FrontAlertState>();
                Signals = a.Signals;
                Fallen = g.Context.Services.Get<SectorIntegrityState>().CountOf(Data.Definitions.SectorStatus.Fallen);
            }

            public void Read(GameManager g, double clock)
            {
                Precedence top = Precedence.Routine;
                int kind = 0;
                for (int i = g.Log.Count - 1; i >= 0; i--)
                {
                    LogEntry e = g.Log[i];
                    if (e.Sequence <= Sequence) break;
                    if (e.Precedence >= Precedence.Immediate && e.Precedence > top)
                    {
                        top = e.Precedence;
                        kind = 1;
                    }
                }

                Sequence = g.Log.Count > 0 ? g.Log.Latest.Sequence : 0;
                FrontAlertState a = g.Context.Services.Get<FrontAlertState>();
                if (a.Signals > Signals && a.SignalPrecedence >= Precedence.Immediate && a.SignalPrecedence > top)
                {
                    top = a.SignalPrecedence;
                    kind = 2;
                }

                Signals = a.Signals;
                int fallen = g.Context.Services.Get<SectorIntegrityState>().CountOf(Data.Definitions.SectorStatus.Fallen);
                if (fallen > Fallen)
                {
                    top = Precedence.Flash;
                    kind = 3;
                }

                Fallen = fallen;
                if (kind == 0) return;
                Events++;
                if (kind == 1) Reports++;
                else if (kind == 2) Alerts++;
                else Falls++;
                if (clock - LastAt < EmergencyFeedback.CooldownSeconds && top <= Last)
                {
                    Held++;
                    return;
                }

                LastAt = clock;
                Last = top;
                Jolts++;
            }
        }

/// <summary>Retira toda la guarnición del sector, una orden por ciclo; devuelve las escuadras retiradas.</summary>
        private static int EmStrip(GameManager game, string sectorId)
        {
            int done = 0;
            FrontSector s = game.Context.Services.Get<PerimeterState>().Find(sectorId);
            foreach (Squad q in s.Squads.ToArray())
            {
                var cmd = new WithdrawSquadCommand(q.Id);
                game.Enqueue(cmd);
                game.Step(1);
                if (cmd.Result == GarrisonResult.Done) done++;
            }

            return done;
        }

                private static void Emergency(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            game.Start();
            game.Step(1);
            int tps = game.Config.TicksPerSecond;
            var feedback = new EmergencyFeedback();
            var quiet = new EmergencyFeedback { ShakeEnabled = false, BlinkEnabled = false };
            var oracle = new JoltOracle();
            var front = new PerimeterModel();
            var map = new LogisticsMapModel();
            double frame = 1.0 / EmFps;
            int framesPerTick = Math.Max(1, EmFps / tps);
            feedback.Observe(game, LogChannelMask.All);
            quiet.Observe(game, LogChannelMask.All);
            // Como Observe, Step se llama una vez antes de medir (con 0 s no cambia nada): su primera llamada puede preparar
            // lo que usa en el hilo medido, unos 4 KB, según el momento del compilador en segundo plano.
            feedback.Step(0);
            quiet.Step(0);
            oracle.Reference(game);

            int pendingSince = -1, acks = 0, stripped = 0, pairStripped = 0, togetherFrames = 0;
            var pairNames = new List<string>();
            int frames = 0, cueChecks = 0, cueFaults = 0, quietFaults = 0, viewChecks = 0, viewFaults = 0;
            int pulsingFrames = 0, steadyFrames = 0, redMinutes = 0, maxRed = 0, offsetFaults = 0, levelFaults = 0;
            float peakX = 0, peakY = 0, quietMoved = 0;
            double longestShake = 0, shakeRun = 0;
            int rises = 0;
            bool above = false;
            long allocated = 0;
            int reloadJolts = -1, absenceJolts = -1, absenceCatchUps = -1, quietMutedAtEnd;
            bool reloadFresh = false;
            string reloadText = string.Empty;
            string firstPulse = string.Empty, firstSteady = string.Empty;
            var fallText = new List<string>();

            for (int minute = 1; minute <= EmDays * 1440; minute++)
            {
                EnduranceActionsOf(game, minute, false);
                if (minute % EnRefillMinutes == 0) BaseAmmo(game);
                if (minute == EmStripMinute) stripped += EmStrip(game, "sec.north_bridge");
                if (minute == EmPairMinute)
                {
                    PerimeterState perimeter = game.Context.Services.Get<PerimeterState>();
                    foreach (FrontSector f in perimeter.Sectors.Where(x => x.Sector.Id != "sec.north_bridge" && x.Sector.Id != EnSector).Take(2).ToArray())
                    {
                        pairStripped += EmStrip(game, f.Sector.Id);
                        pairNames.Add(f.Callsign);
                    }
                }

                // El operador acusa lo pendiente a los EmReaction minutos.
                FrontAlertState alerts = game.Context.Services.Get<FrontAlertState>();
                if (alerts.Count(true) == 0) pendingSince = -1;
                else
                {
                    if (pendingSince < 0) pendingSince = minute;
                    if (minute - pendingSince >= EmReaction && AlertBoardModel.AcknowledgeAll(game) != null)
                    {
                        acks++;
                        pendingSince = -1;
                    }
                }

                if (minute == EmReloadMinute)
                {
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(game, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), game.Config);
                    int before = feedback.Jolts;
                    if (load.Status == LoadStatus.Loaded)
                    {
                        game.Dispose();
                        game = load.Game;
                    }

                    feedback.Observe(game, LogChannelMask.All);
                    quiet.Observe(game, LogChannelMask.All);
                    oracle.Reference(game);
                    reloadJolts = feedback.Jolts - before;
                    reloadFresh = load.Status == LoadStatus.Loaded && reloadJolts == 0;
                    reloadText = game.CurrentTime + " · " + load.Status + " · " + load.Warnings.Count + " AVISOS";
                }

                if (minute == EmAbsenceMinute)
                {
                    int jolts = feedback.Jolts, catchUps = feedback.CatchUps;
                    game.Step(12L * 60 * tps);
                    feedback.Observe(game, LogChannelMask.All);
                    quiet.Observe(game, LogChannelMask.All);
                    oracle.Reference(game);
                    absenceJolts = feedback.Jolts - jolts;
                    absenceCatchUps = feedback.CatchUps - catchUps;
                }

                // Un minuto de campaña a x1: un ciclo cada framesPerTick cuadros.
                for (int t = 0; t < tps; t++)
                {
                    game.Step(1);
                    for (int k = 0; k < framesPerTick; k++)
                    {
                        frames++;
                        double at = feedback.Clock;
                        long a0 = GC.GetAllocatedBytesForCurrentThread();
                        feedback.Observe(game, LogChannelMask.All);
                        feedback.Step(frame);
                        quiet.Observe(game, LogChannelMask.All);
                        quiet.Step(frame);
                        allocated += GC.GetAllocatedBytesForCurrentThread() - a0;
                        if (k == 0) oracle.Read(game, at);

                        peakX = Math.Max(peakX, Math.Abs(feedback.ShakeX));
                        peakY = Math.Max(peakY, Math.Abs(feedback.ShakeY));
                        quietMoved = Math.Max(quietMoved, Math.Abs(quiet.ShakeX) + Math.Abs(quiet.ShakeY));
                        if (!feedback.Shaking && (feedback.ShakeX != 0 || feedback.ShakeY != 0)) offsetFaults++;
                        shakeRun = feedback.Shaking ? shakeRun + frame : 0;
                        longestShake = Math.Max(longestShake, shakeRun);
                        bool now = feedback.Pulse > (EmergencyFeedback.PulseLow + EmergencyFeedback.PulseHigh) / 2;
                        if (now && !above) rises++;
                        above = now;
                        if (feedback.PulsingCount > 0) pulsingFrames++;
                        if (feedback.PulsingCount > 1) togetherFrames++;
                        else if (feedback.RedCount > 0) steadyFrames++;
                    }
                }

                // Destaque: cada sector con lo que dicta su estado y el acuse de sus alertas.
                SectorIntegrityState integrity = game.Context.Services.Get<SectorIntegrityState>();
                alerts = game.Context.Services.Get<FrontAlertState>();
                int red = 0;
                foreach (SectorIntegrity s in integrity.Sectors)
                {
                    cueChecks++;
                    bool isRed = s.Status == Data.Definitions.SectorStatus.Red;
                    if (isRed) red++;
                    bool unacked = alerts.WorstOn(s.Front, true) > Precedence.Routine;
                    SectorCue expect = !isRed ? SectorCue.None : unacked ? SectorCue.Pulsing : SectorCue.Steady;
                    SectorCue cue = feedback.CueOf(s.Sector.Id);
                    if (cue != expect) cueFaults++;
                    if (quiet.CueOf(s.Sector.Id) != (isRed ? SectorCue.Steady : SectorCue.None)) quietFaults++;
                    float level = feedback.LevelOf(s.Sector.Id);
                    float want = expect == SectorCue.Pulsing ? feedback.Pulse : expect == SectorCue.Steady ? EmergencyFeedback.SteadyLevel : 0f;
                    if (Math.Abs(level - want) > 1e-6f) levelFaults++;
                    if (expect == SectorCue.Pulsing && firstPulse.Length == 0)
                        firstPulse = s.Callsign + " EN ROJO CON ALERTA SIN ACUSE EN " + game.CurrentTime;
                    if (expect == SectorCue.Steady && firstSteady.Length == 0)
                        firstSteady = s.Callsign + " EN ROJO CON SUS ALERTAS ACUSADAS EN " + game.CurrentTime;
                }

                if (red > 0) redMinutes++;
                maxRed = Math.Max(maxRed, red);
                if (feedback.RedCount != red) cueFaults++;
                if (feedback.LastCause == JoltCause.Fall && fallText.Count < feedback.FlashJolts && fallText.Count < 3)
                    fallText.Add(game.CurrentTime.ToString());

                // Las vistas encuentran cada sector destacado: tarjeta del frente y, si tiene puesto, marca del plano.
                if (minute % 60 == 0 && feedback.RedCount > 0)
                {
                    front.Refresh(game);
                    map.Refresh(game);
                    foreach (SectorIntegrity s in integrity.Sectors)
                    {
                        if (feedback.CueOf(s.Sector.Id) == SectorCue.None) continue;
                        viewChecks++;
                        bool card = front.Sectors.Any(r => r.Id == s.Sector.Id);
                        bool node = map.Nodes.Any(n => n.SectorId == s.Sector.Id);
                        if (!card || !node) viewFaults++;
                    }
                }
            }

            quietMutedAtEnd = quiet.Muted;
            double seconds = frames * frame;
            Line(string.Format(CultureInfo.InvariantCulture,
                "RADIO: {0} SACUDIDAS ({1} Z O CAÍDA) · {2} EN ESPERA · {3} SUCESOS DE EMERGENCIA ({4} PARTES, {5} ALERTAS, {6} CAÍDAS) · REFERENCIA {7} SACUDIDAS Y {8} EN ESPERA",
                feedback.Jolts, feedback.FlashJolts, feedback.Held, oracle.Events, oracle.Reports, oracle.Alerts, oracle.Falls, oracle.Jolts, oracle.Held));
            Line(string.Format(CultureInfo.InvariantCulture,
                "AMPLITUD MÁXIMA {0:0.00} × {1:0.00} PX · SACUDIDA MÁS LARGA {2:0.00} S · {3} CUADROS DESPLAZADOS SIN SACUDIDA · ÚLTIMA POR {4}",
                peakX, peakY, longestShake, offsetFaults, feedback.LastCause));
            Line(string.Format(CultureInfo.InvariantCulture,
                "SECTORES: HASTA {0} EN ROJO · {1} MIN CON ALGUNO EN ROJO · {2} CUADROS LATIENDO ({9} CON VARIOS A LA VEZ, EN FASE), {3} FIJOS · {4} LECTURAS DE DESTAQUE ({5} FALLOS, {6} DE NIVEL) · {7} ACUSES DEL OPERADOR · SIN GUARNICIÓN: PN ({8} ESCUADRAS) Y {10} ({11} ESCUADRAS)",
                maxRed, redMinutes, pulsingFrames, steadyFrames, cueChecks, cueFaults, levelFaults, acks, stripped, togetherFrames, string.Join(" Y ", pairNames), pairStripped));
            if (firstPulse.Length > 0) Line("  PRIMER LATIDO: " + firstPulse);
            if (firstSteady.Length > 0) Line("  PRIMER FIJO: " + firstSteady);
            if (fallText.Count > 0) Line("  SACUDIDAS POR CAÍDA: " + string.Join(", ", fallText));
            Line(string.Format(CultureInfo.InvariantCulture, "PULSO: {0} LATIDOS EN {1:0} S DE CONSOLA ({2:0.000} HZ)", rises, seconds, rises / seconds));
            Line(string.Format(CultureInfo.InvariantCulture,
                "SIN VIBRACIÓN NI PARPADEO: {0} SACUDIDAS · {1} SUCESOS SOLO CON FILO · DESPLAZAMIENTO MÁXIMO {2:0.00} · {3} FALLOS DE DESTAQUE FIJO",
                quiet.Jolts, quietMutedAtEnd, quietMoved, quietFaults));
            Line(string.Format(CultureInfo.InvariantCulture,
                "CARGA EN {0} · {1} SACUDIDAS AL RETOMAR · AUSENCIA DE 12 H: {2} PUESTAS AL DÍA · {3} SACUDIDAS POR LO PASADO",
                reloadText, reloadJolts, absenceCatchUps, absenceJolts));
            Line(string.Format(CultureInfo.InvariantCulture, "VISTAS: {0} SECTORES DESTACADOS BUSCADOS EN FRENTE Y PLANO ({1} SIN TARJETA O PUESTO) · {2} CUADROS · {3} B RESERVADOS",
                viewChecks, viewFaults, frames, allocated));

            report.Check("SACUDIDA: cada parte o alerta O o Z nuevo y cada caída de sector sacuden la radio, salvo dentro de la espera de otro igual o mayor",
                feedback.Jolts > 0 && feedback.Jolts == oracle.Jolts && feedback.Held == oracle.Held && feedback.Held > 0 && oracle.Falls > 0 && oracle.Alerts + oracle.Reports > 0);
            report.Check("AMPLITUD: sutil (hasta 1,5 px con O y 3 px con Z), breve y de vuelta exacta a su sitio",
                peakX > 0 && peakX <= EmergencyFeedback.FlashAmplitude && peakY <= EmergencyFeedback.FlashAmplitude * EmergencyFeedback.VerticalShare + 1e-6f
                && offsetFaults == 0 && longestShake <= EmergencyFeedback.JoltSeconds + 2 * frame);
            report.Check("DESTAQUE: los sectores rojos laten mientras tienen alertas sin acuse y quedan fijos al acusarlas; fuera de rojo, nada",
                cueFaults == 0 && levelFaults == 0 && pulsingFrames > 0 && steadyFrames > 0 && acks > 0 && maxRed > 1 && togetherFrames > 0);
            report.Check("PULSO: un latido cada dos segundos, común a todos los sectores, muy lejos de tres destellos por segundo",
                Math.Abs(rises / seconds - 1 / EmergencyFeedback.PulsePeriod) < 0.01 && rises / seconds < 3);
            report.Check("AJUSTES: sin vibración ni parpadeo, ninguna sacudida, cada suceso solo enciende el filo y los rojos quedan fijos",
                quiet.Jolts == 0 && quietMoved == 0 && quietMutedAtEnd == oracle.Events && quietFaults == 0);
            report.Check("CARGA Y AUSENCIA: la partida cargada y la puesta al día de 12 horas toman referencia nueva sin sacudir por lo pasado",
                reloadFresh && absenceCatchUps == 1 && absenceJolts == 0);
            report.Check("VISTAS: cada sector destacado tiene su tarjeta en el FRENTE y su puesto en el plano",
                viewChecks > 0 && viewFaults == 0);
            report.Check("COSTE: leer y animar la respuesta de emergencia en cada cuadro no reserva memoria",
                allocated < 4096);
            game.Dispose();
        }
    }
}
