using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem.Settings;

namespace Retaguardia.Tests.EditMode
{
    /// <summary>0.0.72: red de audio táctica (catálogo, síntesis, director y su enlace con la radio, las alertas y los ajustes).</summary>
    public sealed class AudioNetworkTests
    {
        private const double Frame = 1.0 / 30;

        private static GameCatalog _catalog;

        private static GameCatalog Catalog => _catalog ?? (_catalog = GameCatalog.Load(new DirectoryCatalogSource(CatalogLocator.FindDirectory())));

        private static AudioCatalog Audio => Catalog.Audio;

        private sealed class FakeClock : ISimulationClock
        {
            public long Seconds;

            public long CurrentTick => Seconds;

            public int TicksPerSecond => 1;

            public double SimulationSeconds => Seconds;

            public CampaignTime CurrentTime => new CampaignTime(Seconds);

            public DayPhase CurrentPhase => default;
        }

        private static MilitaryLog Log(FakeClock clock = null)
        {
            var log = new MilitaryLog(512, 0);
            if (clock != null) log.AttachClock(clock);
            return log;
        }

        private static int Cue(string id) => Audio.CueIndexOf(id);

        private static int Bus(string id) => Audio.BusIndexOf(id);

        private static void Frames(AudioDirector d, int n, MilitaryLog log, long seconds = 0, AlertBoardModel alerts = null, CommandSettings s = null)
        {
            for (int i = 0; i < n; i++) d.Update(Frame, log, seconds, alerts, s);
        }

        private static InMemoryCatalogSource ProjectCopy() => new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));

        private static JsonObject Entry(JsonArray entries, string id)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                JsonObject o = entries[i].AsObject();
                if (o.GetString("id", string.Empty) == id) return o;
            }

            throw new AssertionException("Sin entrada " + id);
        }

        private static string Rejects(Action<JsonArray> change)
        {
            InMemoryCatalogSource src = ProjectCopy();
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Audio));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Audio, JsonWriter.Write(doc));
            return Assert.Throws<CatalogException>(() => GameCatalog.Load(src)).Message;
        }

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void TheCatalogDefinesBusesCuesTriggersAndAmbientBeds()
        {
            Assert.IsTrue(Catalog.HasAudio);
            Assert.AreEqual(4, Audio.Buses.Count);
            Assert.AreEqual("aud.bus.alerts", Audio.Buses[0].Id, "El canal de alertas es el de más rango.");
            Assert.AreEqual(12, Audio.Cues.Count);
            Assert.AreEqual(5, Audio.Triggers.Count);
            Assert.AreEqual(3, Audio.Ambients.Count);
            for (int i = 1; i < Audio.Triggers.Count; i++)
                Assert.GreaterOrEqual(Audio.Triggers[i - 1].Priority, Audio.Triggers[i].Priority, "Disparadores por prioridad.");
            foreach (AlertTone tone in Enum.GetValues(typeof(AlertTone)))
            {
                AudioDefinition cue = Audio.AlertCue(tone);
                Assert.IsNotNull(cue, tone.ToString());
                Assert.AreEqual(0, cue.BusIndex);
            }

            foreach (AudioDefinition b in Audio.Buses) Assert.GreaterOrEqual(Catalog.Settings.IndexOf(b.Setting), 0, b.Setting);
            foreach (AudioDefinition t in Audio.Triggers) Assert.GreaterOrEqual(t.CueIndex, 0, t.Id);
            foreach (AudioDefinition a in Audio.Ambients)
            {
                Assert.IsTrue(Audio.Cues[a.CueIndex].Loop, a.Id);
                Assert.AreEqual(Bus("aud.bus.ambient"), a.BusIndex);
            }

            Assert.AreEqual(0.45, Audio.Cues[Cue("aud.cue.alert.triple")].Duration, 1e-9, "3 × (0,09 + 0,06) s.");
        }

        [Test]
        public void TheValidatorRejectsBrokenAudioData()
        {
            StringAssert.Contains("ajuste de volumen desconocido", Rejects(e => Entry(e, "aud.bus.radio").Set("setting", "set.audio.nada")));
            StringAssert.Contains("ajuste de AUDIO de 0 a 100", Rejects(e => Entry(e, "aud.bus.radio").Set("setting", "set.display.scale")));
            StringAssert.Contains("orden de canal repetido", Rejects(e => Entry(e, "aud.bus.radio").Set("order", 10)));
            StringAssert.Contains("canal desconocido", Rejects(e => Entry(e, "aud.cue.squelch").Set("bus", "aud.bus.nada")));
            StringAssert.Contains("lecho en bucle", Rejects(e => Entry(e, "aud.trg.squelch").Set("cue", "aud.cue.bed.static")));
            StringAssert.Contains("necesita una señal en bucle", Rejects(e => Entry(e, "aud.amb.static").Set("cue", "aud.cue.squelch")));
            StringAssert.Contains("las da el tablero de alertas", Rejects(e => Entry(e, "aud.trg.squelch").Set("cue", "aud.cue.alert.single")));
            StringAssert.Contains("falta la señal del tono de alerta Triple", Rejects(e => Entry(e, "aud.cue.alert.triple").Remove("alertTone")));
            StringAssert.Contains("el tono Single ya es de", Rejects(e => Entry(e, "aud.cue.alert.double").Set("alertTone", "Single")));
            StringAssert.Contains("canal de más rango", Rejects(e => Entry(e, "aud.cue.alert.single").Set("bus", "aud.bus.radio")));
            StringAssert.Contains("precedencia mínima supera", Rejects(e => Entry(e, "aud.trg.priority").Set("minPrecedence", "Flash")));
            StringAssert.Contains("no caben en el bucle", Rejects(e => Entry(e, "aud.cue.bed.front").Set("loopSeconds", 4)));
            StringAssert.Contains("no puede pasar de 3 s", Rejects(e => Entry(e, "aud.cue.squelch").GetArray("segments")[0].AsObject().Set("seconds", 4)));
            StringAssert.Contains("frecuencia fuera", Rejects(e => Entry(e, "aud.cue.carrier").GetArray("segments")[1].AsObject().Set("freq", 12000)));
            StringAssert.Contains("canal de radio desconocido", Rejects(e => Entry(e, "aud.trg.contact").Set("channels", new JsonArray().Add("Mortar"))));
        }

        // ---------------------------------------------------------------- Síntesis

        [Test]
        public void SynthesisIsDeterministicPeakedAtTheCueGainAndBandLimited()
        {
            foreach (AudioDefinition cue in Audio.Cues)
            {
                float[] a = AudioSynth.Render(cue, 22050);
                float[] b = AudioSynth.Render(cue, 22050);
                Assert.AreEqual(AudioSynth.Hash(a), AudioSynth.Hash(b), cue.Id + ": determinista.");
                Assert.AreEqual(cue.Duration * 22050, a.Length, 2, cue.Id);
                Assert.AreEqual(cue.Gain, a.Max(v => Math.Abs(v)), 1e-5, cue.Id + ": pico en la ganancia.");
                Assert.Greater(AudioSynth.Rms(a), 0, cue.Id);
            }

            Assert.AreNotEqual(AudioSynth.Hash(AudioSynth.Render(Audio.Cues[Cue("aud.cue.squelch")])),
                AudioSynth.Hash(AudioSynth.Render(Audio.Cues[Cue("aud.cue.carrier")])), "Cada señal con su ruido.");

            // Un zumbido de 80 Hz y un tono de 1 kHz a la par: la banda de radio corta el primero y deja el segundo.
            AudioDefinition Pair(AudioBand band) => new AudioDefinition
            {
                Id = "aud.cue.test", Kind = AudioKind.Cue, Gain = 1, Band = band,
                Segments = new[]
                {
                    new AudioSegment { Wave = AudioWave.Sine, Frequency = 80, FrequencyEnd = 80, Seconds = 0.5, Gain = 0.5 },
                    new AudioSegment { Wave = AudioWave.Sine, Frequency = 1000, FrequencyEnd = 1000, Seconds = 0.5, Gain = 0.5, At = 0 },
                },
            };
            float[] full = AudioSynth.Render(Pair(AudioBand.Full));
            float[] radio = AudioSynth.Render(Pair(AudioBand.Radio));
            float[] low = AudioSynth.Render(Pair(AudioBand.Low));
            Assert.AreEqual(Correlation(full, 80), Correlation(full, 1000), 0.02, "Sin filtro, a la par.");
            Assert.Less(Correlation(radio, 80), Correlation(radio, 1000) * 0.5, "La radio corta los graves.");
            Assert.Less(Correlation(low, 1000), Correlation(low, 80) * 0.2, "Los graves cortan el tono.");
        }

        [Test]
        public void AmbientBedsLoopWithoutAClick()
        {
            foreach (AudioDefinition a in Audio.Ambients)
            {
                AudioDefinition bed = Audio.Cues[a.CueIndex];
                float[] data = AudioSynth.Render(bed);
                double typical = 0;
                for (int i = 1; i < data.Length; i++) typical = Math.Max(typical, Math.Abs(data[i] - data[i - 1]));
                double seam = Math.Abs(data[0] - data[data.Length - 1]);
                Assert.LessOrEqual(seam, typical + 1e-6, bed.Id + ": el enlace del bucle no salta más que cualquier otra muestra.");
            }
        }

        // ---------------------------------------------------------------- Director

        [Test]
        public void TheDirectorSkipsTheBacklogAndPlaysTheBestTriggerOfEachPart()
        {
            MilitaryLog log = Log();
            for (int i = 0; i < 20; i++) log.Routine(LogChannel.Logistics, "CONVOY", "PARTE ANTERIOR " + i);
            var d = new AudioDirector(Audio);
            Frames(d, 3, log);
            Assert.AreEqual(0, d.Played, "Los partes de antes del enlace no suenan.");
            log.Routine(LogChannel.Logistics, "CONVOY", "LLEGADA A DEPÓSITO 1");
            d.Update(Frame, log, 0, null, null);
            Assert.AreEqual(1, d.Plays.Count);
            Assert.AreEqual(Cue("aud.cue.squelch"), d.Plays[0].Cue);
            Assert.AreEqual(Bus("aud.bus.radio"), d.Plays[0].Bus);
            log.Routine(LogChannel.Logistics, "CONVOY", "LLEGADA A DEPÓSITO 2");
            d.Update(Frame, log, 0, null, null);
            Assert.AreEqual(0, d.Plays.Count, "Dentro de la espera del disparador no repite.");
            Assert.AreEqual(1, d.HeldByCooldown);
            Frames(d, 80, log);
            log.Routine(LogChannel.Logistics, "CONVOY", "LLEGADA A DEPÓSITO 3");
            log.Immediate(LogChannel.Combat, "SECTOR NORTE", "CONTACTO EN EL PERÍMETRO");
            d.Update(Frame, log, 0, null, null);
            Assert.AreEqual(1, d.Plays.Count, "Un solo disparo de radio por cuadro: gana el de más prioridad.");
            Assert.AreEqual(Cue("aud.cue.breakin"), d.Plays[0].Cue);
            Assert.AreEqual(1, d.HeldByPriority);
            log.Routine(LogChannel.Industry, "LÍNEA 1", "LOTE TERMINADO");
            d.Update(Frame, log, 0, null, null);
            Assert.AreEqual(Cue("aud.cue.teletype"), d.Plays.Single().Cue, "El teletipo va por el puesto, que está libre.");
            Assert.AreEqual(Bus("aud.bus.console"), d.Plays[0].Bus);
            Assert.AreEqual(1, d.FiredBy(Audio.Triggers.ToList().FindIndex(t => t.Id == "aud.trg.teletype")));
            StringAssert.StartsWith("RED DE AUDIO: 4 CANALES · 12 SEÑALES · 3 SONADAS", d.Summary());
            StringAssert.Contains("ÚLTIMA: TELETIPO", d.Summary());

            var other = Log();
            other.Routine(LogChannel.Command, "MANDO", "CAMPAÑA NUEVA");
            d.Update(Frame, other, 0, null, null);
            Assert.AreEqual(0, d.Plays.Count, "Al enlazar con otro registro (repliegue) su historial no suena.");
            Assert.AreEqual(2, d.Binds);
        }

        [Test]
        public void VoicesLimitEachBusAndTheConsoleCanRequestItsCue()
        {
            var d = new AudioDirector(Audio);
            int key = Cue("aud.cue.key");
            MilitaryLog log = Log();
            d.Update(Frame, log, 0, null, null);
            Assert.IsTrue(d.Request(key));
            Assert.IsTrue(d.Request(key));
            Assert.IsTrue(d.Request(key));
            Assert.IsFalse(d.Request(key), "El puesto tiene 3 voces.");
            Assert.AreEqual(1, d.HeldByVoices);
            Assert.IsFalse(d.Request(Cue("aud.cue.bed.static")), "Un lecho no se pide suelto.");
            d.Update(0.05, log, 0, null, null);
            Assert.IsTrue(d.Request(key), "Pasada la pulsación, la voz queda libre.");
        }

        [Test]
        public void AnAlertToneDucksTheLowerBusesWhileItSounds()
        {
            GameManager game = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            game.Start();
            var board = new AlertBoardModel();
            var d = new AudioDirector(Audio);
            int radio = Bus("aud.bus.radio"), ambient = Bus("aud.bus.ambient"), alerts = Bus("aud.bus.alerts");
            // El director no juzga el tablero: le basta su señal. Se fuerza con un tablero real de una campaña en curso.
            d.Update(Frame, game.Log, 0, board, null);
            Assert.AreEqual(1f, d.Duck(radio));
            Assert.IsTrue(d.Request(Audio.AlertCue(AlertTone.Double).KindIndex));
            d.Update(Frame, game.Log, 0, board, null);
            d.Update(Frame, game.Log, 0, board, null);
            Assert.AreEqual(Audio.Buses[alerts].Duck, d.Duck(radio), 1e-6, "La radio baja mientras suena la alerta.");
            Assert.AreEqual(Audio.Buses[alerts].Duck, d.Duck(ambient), 1e-6);
            Assert.AreEqual(1f, d.Duck(alerts));
            Frames(d, 60, game.Log, 0, board);
            Assert.AreEqual(1f, d.Duck(radio), 1e-6, "Y recupera su nivel al callar.");
            Assert.AreEqual(1f, d.Duck(ambient), 1e-6);
            game.Dispose();
        }

        [Test]
        public void AmbientBedsFollowTheRadioTrafficOfTheLastCampaignHour()
        {
            var clock = new FakeClock { Seconds = 6 * 3600 };
            MilitaryLog log = Log(clock);
            var d = new AudioDirector(Audio);
            int stat = Audio.Ambients.ToList().FindIndex(a => a.Id == "aud.amb.static");
            int plant = Audio.Ambients.ToList().FindIndex(a => a.Id == "aud.amb.plant");
            int front = Audio.Ambients.ToList().FindIndex(a => a.Id == "aud.amb.front");
            Frames(d, 300, log, clock.Seconds);
            Assert.AreEqual(1f, d.AmbientLevel(stat), 0.02, "La estática está siempre.");
            Assert.AreEqual(0.3f, d.AmbientLevel(plant), 0.02, "La maquinaria en su base.");
            Assert.AreEqual(0f, d.AmbientLevel(front), 0.02, "Sin combate, el frente calla.");
            for (int i = 0; i < 8; i++)
            {
                clock.Seconds += 60;
                log.Routine(LogChannel.Combat, "SECTOR " + i, "FUEGO DE CONTENCIÓN " + i);
                log.Routine(LogChannel.Industry, "LÍNEA " + i, "LOTE " + i);
            }

            Frames(d, 300, log, clock.Seconds);
            Assert.AreEqual(1f, d.AmbientLevel(front), 0.02, "8 partes de combate en la hora: fuego pleno.");
            Assert.AreEqual(0.3f + 0.7f * 8 / 12, d.AmbientLevel(plant), 0.02);
            clock.Seconds += 2 * 3600;
            Frames(d, 300, log, clock.Seconds);
            Assert.AreEqual(0f, d.AmbientLevel(front), 0.02, "Pasada la hora sin partes, vuelve a callar.");
        }

        [Test]
        public void BusGainsFollowTheCommandSettings()
        {
            var s = new CommandSettings(Catalog.Settings);
            var d = new AudioDirector(Audio);
            MilitaryLog log = Log();
            d.Update(Frame, log, 0, null, s);
            Assert.AreEqual(0.7f, d.BusGain(Bus("aud.bus.radio")), 1e-6);
            Assert.AreEqual(0.6f, d.BusGain(Bus("aud.bus.console")), 1e-6);
            Assert.AreEqual(0.45f, d.BusGain(Bus("aud.bus.ambient")), 1e-6);
            Assert.AreEqual(1f, d.BusGain(Bus("aud.bus.alerts")), 1e-6);
            s.SetNumber("set.audio.radio", 25);
            s.SetNumber("set.audio.alerts", 50);
            d.Update(Frame, log, 0, null, s);
            Assert.AreEqual(0.25f, d.BusGain(Bus("aud.bus.radio")), 1e-6);
            Assert.AreEqual(0.5f, d.BusGain(Bus("aud.bus.alerts")), 1e-6);
            int stat = Audio.Ambients.ToList().FindIndex(a => a.Id == "aud.amb.static");
            Frames(d, 300, log, 0, null, s);
            Assert.AreEqual(0.45f, d.AmbientGain(stat), 0.01, "El lecho sale por el volumen de su canal.");
        }

        [Test]
        public void TheDirectorNeverTouchesTheSimulation()
        {
            GameManager a = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            GameManager b = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            a.Start();
            b.Start();
            int tps = a.Config.TicksPerSecond;
            var d = new AudioDirector(Audio);
            var board = new AlertBoardModel();
            var s = new CommandSettings(Catalog.Settings);
            for (int minute = 0; minute < 240; minute++)
            {
                a.Step(tps);
                b.Step(tps);
                board.Refresh(b);
                for (int f = 0; f < 10; f++) d.Update(0.1, b.Log, b.CurrentTime.TotalSeconds, board, s);
            }

            Assert.AreEqual(a.ComputeStateHash(), b.ComputeStateHash());
            Assert.Greater(d.Played, 0, "Cuatro horas de campaña suenan.");
            Assert.Greater(d.EntriesHeard, 0);
            a.Dispose();
            b.Dispose();
        }

        private static double Correlation(float[] data, double hz)
        {
            double re = 0, im = 0;
            for (int i = 0; i < data.Length; i++)
            {
                double w = 2 * Math.PI * hz * i / AudioSynth.DefaultSampleRate;
                re += data[i] * Math.Cos(w);
                im += data[i] * Math.Sin(w);
            }

            return Math.Sqrt(re * re + im * im) / data.Length;
        }
    }
}
