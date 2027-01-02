using System;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Timing;

namespace Retaguardia.SaveSystem
{
    /// <summary>Cabecera legible de una partida guardada (sin restaurarla).</summary>
    public sealed class SaveHeader
    {
        public int Schema { get; internal set; }

        public string GameVersion { get; internal set; }

        public DateTime SavedAtUtc { get; internal set; }

        public string CampaignTime { get; internal set; }

        public long Tick { get; internal set; }

        public ulong Seed { get; internal set; }

        public string Reason { get; internal set; }

        /// <summary>Velocidad que tenía el mando al archivar (0.0.92); nula en archivos anteriores.</summary>
        public SimSpeed? Speed { get; internal set; }

        /// <summary>El mando archivó la campaña en pausa: la ausencia no se computa (0.0.92).</summary>
        public bool ArchivedPaused => Speed.HasValue && Speed.Value == SimSpeed.Paused;
    }

    /// <summary>
    /// Documento save.json: { format, schema, gameVersion, savedAtUtc, campaignTime, tick, seed,
    /// reason, speed, checksum, game }. La velocidad del mando (0.0.92) va fuera de la suma de control: la restaura el
    /// ajuste VELOCIDAD AL ABRIR LA CAMPAÑA y una campaña archivada en pausa no computa la ausencia. La suma de control (FNV-1a de la serialización compacta de
    /// "game") detecta archivos truncados o editados a mano.
    /// </summary>
    public static class SaveDocument
    {
        public const string Format = "RETAGUARDIA-SAVE";

        /// <summary>Esquema actual del documento. Cada cambio incompatible añade una migración.</summary>
        public const int CurrentSchema = 1;

        public static JsonObject Build(GameManager game, DateTime savedAtUtc, string reason) => Build(game, savedAtUtc, reason, game.Speed);

        public static JsonObject Build(GameManager game, DateTime savedAtUtc, string reason, SimSpeed speed)
        {
            JsonObject snapshot = GameSnapshot.Capture(game);
            return new JsonObject()
                .Set("format", Format)
                .Set("schema", CurrentSchema)
                .Set("gameVersion", GameVersion.Current)
                .Set("savedAtUtc", savedAtUtc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture))
                .Set("campaignTime", game.CurrentTime.ToString())
                .Set("tick", game.Engine.CompletedTicks)
                .Set("seed", GameSnapshot.Hex(game.Config.Seed))
                .Set("reason", reason ?? "MANUAL")
                .Set("speed", speed.ToString().ToUpperInvariant())
                .Set("checksum", Checksum(snapshot))
                .Set("game", snapshot);
        }

        public static string Checksum(JsonObject game)
        {
            return GameSnapshot.Hex(StateHasher.HashString(JsonWriter.Write(game, false)));
        }

        /// <summary>Analiza el texto y verifica formato e integridad. No migra.</summary>
        public static JsonObject Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) throw new SaveDataException("Archivo de partida vacío.");
            JsonObject doc;
            try
            {
                doc = JsonReader.ParseObject(text);
            }
            catch (JsonException ex)
            {
                throw new SaveDataException("Archivo de partida ilegible: " + ex.Message, ex);
            }

            try
            {
                if (doc.GetString("format") != Format) throw new SaveDataException("No es una partida de RETAGUARDIA.");
                JsonObject game = doc.GetObject("game");
                string expected = doc.GetString("checksum");
                string actual = Checksum(game);
                if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
                {
                    throw new SaveDataException("Suma de control no coincide (" + expected + " frente a " + actual + "): archivo alterado o incompleto.");
                }
            }
            catch (JsonException ex)
            {
                throw new SaveDataException("Estructura de partida inválida: " + ex.Message, ex);
            }

            return doc;
        }

        /// <summary>Velocidad archivada; nula si falta o no se reconoce (archivos anteriores a 0.0.92).</summary>
        public static SimSpeed? ParseSpeed(string text)
        {
            switch ((text ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "PAUSED": return SimSpeed.Paused;
                case "X1": return SimSpeed.X1;
                case "X2": return SimSpeed.X2;
                case "X4": return SimSpeed.X4;
                default: return null;
            }
        }

        public static SaveHeader ReadHeader(JsonObject doc)
        {
            DateTime saved;
            if (!DateTime.TryParse(doc.GetString("savedAtUtc"), CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out saved))
            {
                throw new SaveDataException("Fecha de guardado ilegible.");
            }

            return new SaveHeader
            {
                Schema = doc.GetInt("schema"),
                GameVersion = doc.GetString("gameVersion", "?"),
                SavedAtUtc = DateTime.SpecifyKind(saved, DateTimeKind.Utc),
                CampaignTime = doc.GetString("campaignTime", "?"),
                Tick = doc.GetLong("tick", 0),
                Seed = GameSnapshot.ParseHex(doc.GetString("seed"), "seed"),
                Reason = doc.GetString("reason", "?"),
                Speed = ParseSpeed(doc.GetString("speed", string.Empty)),
            };
        }
    }
}
