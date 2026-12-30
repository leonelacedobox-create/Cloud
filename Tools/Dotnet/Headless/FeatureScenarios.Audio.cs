using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem.Settings;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int AnDays = 3;

        private const int AnFps = 20;

        /// <summary>
        /// 0.0.72: red de audio táctica sobre una campaña real de tres jornadas (dos a x1 y una a x4, a 20 cuadros por
        /// segundo real): señales por canal y disparador, esperas y voces cumplidas, atenuación por las alertas, lechos
        /// que siguen al tráfico, síntesis de todas las señales, coste por cuadro y huella de la partida intacta.
        /// </summary>
        private static void AudioNetwork(Report report, ulong seed)
        {
            GameCatalog catalog = GameCatalog.LoadDefault();
            AudioCatalog audio = catalog.Audio;
            Line("RED DE AUDIO: " + audio.Buses.Count + " CANALES, " + audio.Cues.Count + " SEÑALES, " + audio.Triggers.Count
                 + " DISPARADORES, " + audio.Ambients.Count + " LECHOS");
            foreach (AudioDefinition b in audio.Buses)
                Line("  CANAL " + b.Name + ": " + b.Voices + " VOCES, ATENÚA A " + F(b.Duck) + " · " + b.Setting);

            // ------------------------------------------------------------ Síntesis
            var watch = Stopwatch.StartNew();
            long samples = 0;
            bool synthOk = true;
            ulong setHash = 1469598103934665603UL, setHash2 = 1469598103934665603UL;
            foreach (AudioDefinition cue in audio.Cues)
            {
                float[] data = AudioSynth.Render(cue);
                samples += data.Length;
                double peak = data.Max(v => Math.Abs(v));
                synthOk &= Math.Abs(peak - cue.Gain) < 1e-5 && Math.Abs(data.Length - cue.Duration * AudioSynth.DefaultSampleRate) <= 2;
                setHash = (setHash ^ AudioSynth.Hash(data)) * 1099511628211UL;
            }

            watch.Stop();
            double synthMs = watch.Elapsed.TotalMilliseconds;
            foreach (AudioDefinition cue in audio.Cues) setHash2 = (setHash2 ^ AudioSynth.Hash(AudioSynth.Render(cue))) * 1099511628211UL;
            Line(string.Format(CultureInfo.InvariantCulture, "SÍNTESIS: {0} SEÑALES, {1} MUESTRAS ({2:0.00} s) EN {3:0.0} ms; HUELLA {4:X16}",
                audio.Cues.Count, samples, samples / (double)AudioSynth.DefaultSampleRate, synthMs, setHash));
            report.Check("SÍNTESIS: cada señal con su duración y su pico de catálogo, idéntica en dos síntesis (< 500 ms todas)",
                synthOk && setHash == setHash2 && synthMs < 500);

            // ------------------------------------------------------------ Campaña
            GameManager game = Program.CreateGame(seed);
            game.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            int tps = game.Config.TicksPerSecond;
            game.Step(1);
            twin.Step(1);
            var ledgerGame = new AlertLedger(true);
            var ledgerTwin = new AlertLedger(true);
            int driven = 0;
            var opsGame = new IndustryOperator(IndustryOperator.PlanUpTo(15)) { MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true };
            var opsTwin = new IndustryOperator(IndustryOperator.PlanUpTo(15)) { MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true };
            var settings = new CommandSettings(catalog.Settings);
            var board = new AlertBoardModel();
            var director = new AudioDirector(audio);
            // Director gemelo sobre la partida gemela: el mismo tráfico ha de sonar igual, señal por señal y cuadro por cuadro.
            var twinDirector = new AudioDirector(audio);
            var twinBoard = new AlertBoardModel();
            ulong playHash = 1469598103934665603UL, twinHash = 1469598103934665603UL;
            // Media jornada antes de enlazar: su tráfico no debe sonar.
            for (int m = 0; m < 720; m++) Drive(game, twin, ++driven, ledgerGame, ledgerTwin, opsGame, opsTwin, tps);

            director.Update(1.0 / AnFps, game.Log, game.CurrentTime.TotalSeconds, board, settings);
            twinDirector.Update(1.0 / AnFps, twin.Log, twin.CurrentTime.TotalSeconds, twinBoard, settings);
            bool backlogSilent = director.Played == 0 && director.Plays.Count == 0 && game.Log.Count > 0;
            var lastFire = new double[audio.Triggers.Count];
            var minGap = new double[audio.Triggers.Count];
            for (int t = 0; t < lastFire.Length; t++)
            {
                lastFire[t] = double.NegativeInfinity;
                minGap[t] = double.PositiveInfinity;
            }

            var voiceEnds = new List<double>[audio.Buses.Count];
            for (int b = 0; b < voiceEnds.Length; b++) voiceEnds[b] = new List<double>();
            var maxVoices = new int[audio.Buses.Count];
            var ambientSum = new double[audio.Ambients.Count];
            var ambientMax = new double[audio.Ambients.Count];
            long ambientSamples = 0, frames = 0, duckedFrames = 0;
            double minRadioDuck = 1;
            int radio = audio.BusIndexOf("aud.bus.radio");
            int minutes = AnDays * 1440 - 720;
            for (int minute = 0; minute < minutes; minute++)
            {
                bool fast = minute >= minutes - 1440;
                Drive(game, twin, ++driven, ledgerGame, ledgerTwin, opsGame, opsTwin, tps);
                if (minute % 5 == 0)
                {
                    board.Refresh(game);
                    twinBoard.Refresh(twin);
                }

                int perMinute = fast ? AnFps / 4 : AnFps;
                for (int f = 0; f < perMinute; f++)
                {
                    director.Update(1.0 / AnFps, game.Log, game.CurrentTime.TotalSeconds, board, settings);
                    twinDirector.Update(1.0 / AnFps, twin.Log, twin.CurrentTime.TotalSeconds, twinBoard, settings);
                    frames++;
                    for (int i = 0; i < director.Plays.Count; i++) playHash = (playHash ^ (ulong)(frames * 64 + director.Plays[i].Cue)) * 1099511628211UL;
                    for (int i = 0; i < twinDirector.Plays.Count; i++) twinHash = (twinHash ^ (ulong)(frames * 64 + twinDirector.Plays[i].Cue)) * 1099511628211UL;
                    double now = director.Now;
                    for (int i = 0; i < director.Plays.Count; i++)
                    {
                        AudioPlay p = director.Plays[i];
                        if (p.Trigger >= 0)
                        {
                            minGap[p.Trigger] = Math.Min(minGap[p.Trigger], now - lastFire[p.Trigger]);
                            lastFire[p.Trigger] = now;
                        }

                        List<double> ends = voiceEnds[p.Bus];
                        ends.RemoveAll(e => e <= now);
                        ends.Add(now + audio.Cues[p.Cue].Duration);
                        maxVoices[p.Bus] = Math.Max(maxVoices[p.Bus], ends.Count);
                    }

                    float duck = director.Duck(radio);
                    if (duck < 0.999f) duckedFrames++;
                    minRadioDuck = Math.Min(minRadioDuck, duck);
                    for (int a = 0; a < ambientSum.Length; a++)
                    {
                        double level = director.AmbientLevel(a);
                        ambientSum[a] += level;
                        ambientMax[a] = Math.Max(ambientMax[a], level);
                    }

                    ambientSamples++;
                }
            }

            for (int b = 0; b < audio.Buses.Count; b++)
                Line("  " + audio.Buses[b].Name + ": " + director.PlayedOn(b) + " SEÑALES, HASTA " + maxVoices[b] + " A LA VEZ");
            for (int t = 0; t < audio.Triggers.Count; t++)
            {
                AudioDefinition d = audio.Triggers[t];
                Line(string.Format(CultureInfo.InvariantCulture, "  DISPARADOR {0,-26} {1,5} DISPAROS  ESPERA {2,4:0.0} s  MÍNIMA ENTRE DISPAROS {3}",
                    d.Name, director.FiredBy(t), d.Cooldown, double.IsInfinity(minGap[t]) ? "—" : minGap[t].ToString("0.00", CultureInfo.InvariantCulture) + " s"));
            }

            for (int a = 0; a < audio.Ambients.Count; a++)
                Line(string.Format(CultureInfo.InvariantCulture, "  LECHO {0,-28} MEDIA {1:0.00}  MÁXIMA {2:0.00}", audio.Ambients[a].Name,
                    ambientSum[a] / Math.Max(1, ambientSamples), ambientMax[a]));
            Line(string.Format(CultureInfo.InvariantCulture,
                "CAMPAÑA: {0} CUADROS, {1} PARTES OÍDOS, {2} SEÑALES ({3} DE ALERTA, {4} RECORDATORIOS); CONTENIDAS {5} POR ESPERA, {6} POR PRIORIDAD, {7} POR VOCES",
                frames, director.EntriesHeard, director.Played, director.AlertsPlayed, director.Reminders, director.HeldByCooldown, director.HeldByPriority, director.HeldByVoices));
            Line("  " + director.Summary());
            Line("  PARTES POR RED: " + string.Join(" · ", Enum.GetValues(typeof(Core.Logging.LogChannel)).Cast<Core.Logging.LogChannel>()
                .Select(c => c.ToString().ToUpperInvariant() + " " + game.Log.PostedOn(c))));
            bool cooldownsKept = true, voicesKept = true, allFired = true;
            for (int t = 0; t < audio.Triggers.Count; t++)
            {
                cooldownsKept &= double.IsInfinity(minGap[t]) || minGap[t] >= audio.Triggers[t].Cooldown - 1e-9;
            }

            for (int b = 0; b < audio.Buses.Count; b++) voicesKept &= maxVoices[b] <= audio.Buses[b].Voices;
            int routine = Array.FindIndex(audio.Triggers.ToArray(), t => t.Id == "aud.trg.squelch");
            int teletype = Array.FindIndex(audio.Triggers.ToArray(), t => t.Id == "aud.trg.teletype");
            allFired = director.FiredBy(routine) > 0 && director.FiredBy(teletype) > 0;
            report.Check("RADIO: los partes previos al enlace no suenan; cada disparador respeta su espera y cada canal sus voces",
                backlogSilent && cooldownsKept && voicesKept && allFired && director.HeldByCooldown > 0);

            int plant = Array.FindIndex(audio.Ambients.ToArray(), a => a.Id == "aud.amb.plant");
            int stat = Array.FindIndex(audio.Ambients.ToArray(), a => a.Id == "aud.amb.static");
            AudioDefinition plantDef = audio.Ambients[plant];
            report.Check("AMBIENTE: la estática se mantiene y la maquinaria sube por encima de su base con el tráfico de industria",
                ambientMax[stat] > 0.99 && ambientMax[plant] > plantDef.Base + 0.1 && ambientMax[plant] <= plantDef.Base + plantDef.Span + 1e-6);

            bool alertsDuck = director.AlertsPlayed == 0 || (duckedFrames > 0 && minRadioDuck <= audio.Buses[0].Duck + 1e-6);
            Line(string.Format(CultureInfo.InvariantCulture, "ATENUACIÓN: RADIO ATENUADA EN {0} CUADROS, MÍNIMO {1:0.00}", duckedFrames, minRadioDuck));
            report.Check("ALERTAS: cada señal de alerta del tablero suena por su canal y atenúa a la radio y al ambiente", alertsDuck);

            bool identical = game.ComputeStateHash() == twin.ComputeStateHash();
            Line(string.Format(CultureInfo.InvariantCulture, "REPRODUCIBILIDAD: HUELLA DE SEÑALES {0:X16} · GEMELA {1:X16}", playHash, twinHash));
            report.Check("SIMULACIÓN: la red de audio no altera la partida y el mismo tráfico suena igual en la gemela",
                identical && playHash == twinHash && director.Played == twinDirector.Played);

            // ------------------------------------------------------------ Coste
            for (int i = 0; i < 200; i++) director.Update(1.0 / AnFps, game.Log, game.CurrentTime.TotalSeconds, board, settings);
            var cost = new Stopwatch();
            long before = GC.GetAllocatedBytesForCurrentThread();
            cost.Start();
            const int updates = 20000;
            for (int i = 0; i < updates; i++)
            {
                if (i % AnFps == 0) game.Step(tps);
                director.Update(1.0 / AnFps, game.Log, game.CurrentTime.TotalSeconds, board, settings);
            }

            cost.Stop();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            double gameBytes = 0;
            // El paso de la campaña asigna por su cuenta: se descuenta midiendo el mismo paso sin director.
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < updates / AnFps; i++) twin.Step(tps);
            gameBytes = GC.GetAllocatedBytesForCurrentThread() - b0;
            double perFrame = Math.Max(0, bytes - gameBytes) / updates;
            double us = cost.Elapsed.TotalMilliseconds * 1000 / updates;
            Line(string.Format(CultureInfo.InvariantCulture, "COSTE: {0:0.00} µs POR CUADRO (CON EL PASO DE CAMPAÑA), {1:0.00} B POR CUADRO DEL DIRECTOR", us, perFrame));
            report.Check("RED DE AUDIO: coste por cuadro < 50 µs y < 1 B de asignación del director", us < 50 && perFrame < 1);
            game.Dispose();
            twin.Dispose();
        }

        /// <summary>Un minuto de la campaña de audio en las dos partidas: frente en explotación intensiva y operador de alertas.</summary>
        private static void Drive(GameManager game, GameManager twin, int minute, AlertLedger lg, AlertLedger lt, IndustryOperator og, IndustryOperator ot, int tps)
        {
            // Base Central operada como en la campaña de colas: líneas, utillaje y órdenes de fabricación por la red de industria.
            og.Decide(game);
            ot.Decide(twin);
            if (minute % 60 == 0)
            {
                Requisition(game);
                Requisition(twin);
            }

            foreach (GameManager g in new[] { game, twin })
            {
                EnduranceActionsOf(g, minute, false);
                if (minute % EnRefillMinutes == 0) BaseAmmo(g);
            }

            AlertOperator(game, minute, lg);
            AlertOperator(twin, minute, lt);
            game.Step(tps);
            twin.Step(tps);
        }
    }
}
