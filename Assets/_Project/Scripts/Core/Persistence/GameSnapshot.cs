using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;

namespace Retaguardia.Core.Persistence
{
    /// <summary>
    /// Instantánea del estado completo de la simulación: ciclo, flujos de azar, historial de
    /// radio y participantes. Formato JSON; los enteros de 64 bits se guardan en hexadecimal.
    /// </summary>
    public static class GameSnapshot
    {
        public const int LogHistoryEntries = 256;

        public static JsonObject Capture(GameManager game)
        {
            if (game == null) throw new ArgumentNullException(nameof(game));
            if (game.Engine.IsExecuting) throw new InvalidOperationException("No se puede capturar durante un ciclo.");

            var root = new JsonObject()
                .Set("tick", game.Engine.CompletedTicks)
                .Set("seed", Hex(game.Config.Seed))
                .Set("ticksPerSecond", game.Config.TicksPerSecond)
                .Set("campaignTime", game.CurrentTime.ToString());

            var rng = new JsonObject();
            foreach (KeyValuePair<string, DeterministicRandom> stream in game.Context.RandomStreams)
            {
                RandomState s = stream.Value.GetState();
                rng.Set(stream.Key, new JsonArray().Add(Hex(s.S0)).Add(Hex(s.S1)).Add(Hex(s.S2)).Add(Hex(s.S3)));
            }

            root.Set("rng", rng);

            var participants = new JsonObject();
            foreach (ISaveParticipant participant in EnumerateParticipants(game))
            {
                if (participants.Has(participant.SaveKey))
                {
                    throw new InvalidOperationException("Clave de guardado duplicada: '" + participant.SaveKey + "'.");
                }

                participants.Set(participant.SaveKey, participant.CaptureState() ?? new JsonObject());
            }

            // Datos sin destinatario conservados de un archivo de una versión posterior (0.0.93): se reescriben tal cual.
            IReadOnlyList<KeyValuePair<string, JsonObject>> retained = game.RetainedParticipants;
            for (int i = 0; i < retained.Count; i++)
            {
                if (!participants.Has(retained[i].Key)) participants.Set(retained[i].Key, retained[i].Value);
            }

            root.Set("participants", participants);

            var log = new JsonArray();
            foreach (LogEntry e in game.Log.ExportHistory(LogHistoryEntries))
            {
                log.Add(new JsonObject()
                    .Set("q", e.Sequence)
                    .Set("t", e.Tick)
                    .Set("s", e.Time.TotalSeconds)
                    .Set("c", (int)e.Channel)
                    .Set("p", (int)e.Precedence)
                    .Set("o", e.Origin)
                    .Set("m", e.Message)
                    .Set("r", e.Repeat));
            }

            root.Set("log", log);
            return root;
        }

        /// <summary>Aplica la instantánea sobre un núcleo recién inicializado. Uso interno de <see cref="GameManager"/>.</summary>
        internal static void Restore(GameManager game, JsonObject root, RestoreContext context)
        {
            ulong seed = ParseHex(root.GetString("seed"), "seed");
            if (seed != game.Config.Seed)
            {
                throw new SaveDataException("La semilla de la partida (" + Hex(seed) + ") no coincide con la configuración (" + game.Config.SeedHex + ").");
            }

            int tps = root.GetInt("ticksPerSecond");
            if (tps != game.Config.TicksPerSecond)
            {
                throw new SaveDataException("Frecuencia de simulación incompatible: " + tps + " frente a " + game.Config.TicksPerSecond + ".");
            }

            long tick = root.GetLong("tick");
            if (tick < 0) throw new SaveDataException("Ciclo negativo en la partida.");
            game.Engine.RestoreCompletedTicks(tick);

            JsonObject rng = root.GetObject("rng");
            foreach (string id in rng.Keys)
            {
                JsonArray parts = rng.GetArray(id);
                if (parts.Count != 4) throw new SaveDataException("Estado de azar inválido para '" + id + "'.");
                var state = new RandomState(
                    ParseHex(parts[0].AsString(), id), ParseHex(parts[1].AsString(), id),
                    ParseHex(parts[2].AsString(), id), ParseHex(parts[3].AsString(), id));
                if (state.IsZero) throw new SaveDataException("Estado de azar nulo para '" + id + "'.");
                game.Context.GetRandomStream(id).SetState(state);
            }

            JsonObject participants = root.GetObject("participants");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (ISaveParticipant participant in EnumerateParticipants(game))
            {
                seen.Add(participant.SaveKey);
                JsonValue data;
                if (!participants.TryGet(participant.SaveKey, out data) || data.Type != JsonType.Object)
                {
                    context.NoteFresh(participant.SaveKey, "SIN DATOS GUARDADOS PARA " + participant.SaveKey + ": ESTADO INICIAL");
                    continue;
                }

                try
                {
                    participant.RestoreState((JsonObject)data, context);
                    context.NoteRestored(participant.SaveKey);
                }
                catch (JsonException ex)
                {
                    throw new SaveDataException("Datos corruptos en '" + participant.SaveKey + "': " + ex.Message, ex);
                }
            }

            foreach (string key in participants.Keys)
            {
                if (seen.Contains(key)) continue;
                JsonValue orphan;
                if (context.RetainOrphans && participants.TryGet(key, out orphan) && orphan.Type == JsonType.Object)
                {
                    game.Retain(key, (JsonObject)orphan);
                    context.NoteRetained(key, "DATOS SIN DESTINATARIO CONSERVADOS: " + key);
                }
                else
                {
                    context.NoteDiscarded(key, "DATOS SIN DESTINATARIO DESCARTADOS: " + key);
                }
            }

            IReadOnlyList<ISimulationSystem> systems = game.Systems.Systems;
            for (int i = 0; i < systems.Count; i++)
            {
                if (systems[i] is IRestoreFinalizer f) f.OnRestoreCompleted(context);
            }

            IReadOnlyList<object> services = game.Context.Services.All;
            for (int i = 0; i < services.Count; i++)
            {
                if (services[i] is IRestoreFinalizer f) f.OnRestoreCompleted(context);
            }

            var history = new List<LogEntry>();
            foreach (JsonValue v in root.GetArray("log", true).Items)
            {
                JsonObject e = v.AsObject();
                int channel = e.GetInt("c");
                int precedence = e.GetInt("p");
                if (channel < 0 || channel >= LogLabels.ChannelCount || precedence < 0 || precedence >= LogLabels.PrecedenceCount)
                {
                    continue;
                }

                history.Add(new LogEntry(e.GetLong("q"), e.GetLong("t"), new CampaignTime(e.GetLong("s")),
                    (LogChannel)channel, (Precedence)precedence, e.GetString("o"), e.GetString("m"), Math.Max(1, e.GetInt("r"))));
            }

            game.Log.RestoreHistory(history);
        }

        public static IEnumerable<ISaveParticipant> EnumerateParticipants(GameManager game)
        {
            IReadOnlyList<ISimulationSystem> systems = game.Systems.Systems;
            for (int i = 0; i < systems.Count; i++)
            {
                if (systems[i] is ISaveParticipant p) yield return p;
            }

            IReadOnlyList<object> services = game.Context.Services.All;
            for (int i = 0; i < services.Count; i++)
            {
                if (services[i] is ISaveParticipant p) yield return p;
            }
        }

        public static string Hex(ulong value) => value.ToString("X16", CultureInfo.InvariantCulture);

        public static ulong ParseHex(string text, string what)
        {
            ulong value;
            if (text == null || text.Length == 0 || text.Length > 16
                || !ulong.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value))
            {
                throw new SaveDataException("Valor hexadecimal inválido en '" + what + "'.");
            }

            return value;
        }
    }
}
