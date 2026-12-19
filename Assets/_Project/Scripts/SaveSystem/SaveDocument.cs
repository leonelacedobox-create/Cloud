using System;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;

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
    }

    /// <summary>
    /// Documento save.json: { format, schema, gameVersion, savedAtUtc, campaignTime, tick, seed,
    /// reason, checksum, game }. La suma de control (FNV-1a de la serialización compacta de
    /// "game") detecta archivos truncados o editados a mano.
    /// </summary>
    public static class SaveDocument
    {
        public const string Format = "RETAGUARDIA-SAVE";

        /// <summary>Esquema actual del documento. Cada cambio incompatible añade una migración.</summary>
        public const int CurrentSchema = 1;

        public static JsonObject Build(GameManager game, DateTime savedAtUtc, string reason)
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
            };
        }
    }
}
