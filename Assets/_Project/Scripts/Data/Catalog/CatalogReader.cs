using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Numerics;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Utilidades de lectura con acumulación de errores: un fallo en una entrada no detiene
    /// la validación del resto, para entregar al diseñador la lista completa de problemas.
    /// </summary>
    public sealed class CatalogReader
    {
        private readonly List<string> _errors = new List<string>();
        private readonly ICatalogSource _source;

        public CatalogReader(ICatalogSource source)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
        }

        public IReadOnlyList<string> Errors => _errors;

        public ItemCatalog Items { get; set; }

        public void Error(string message) => _errors.Add(message);

        public void ThrowIfErrors()
        {
            if (_errors.Count > 0) throw new CatalogException(_errors.ToArray());
        }

        /// <summary>Lee la lista "entries" de un documento; valida el número de esquema.</summary>
        public IReadOnlyList<JsonObject> Entries(string documentName, bool required)
        {
            var result = new List<JsonObject>();
            string json;
            if (!_source.TryRead(documentName, out json))
            {
                if (required) Error(documentName + ".json: documento obligatorio ausente en " + _source.Description + ".");
                return result;
            }

            try
            {
                JsonObject root = JsonReader.ParseObject(json);
                int schema = root.GetInt("schema");
                if (schema != CatalogDocuments.SchemaVersion)
                {
                    Error(documentName + ".json: esquema " + schema + " no soportado (se espera " + CatalogDocuments.SchemaVersion + ").");
                    return result;
                }

                JsonArray entries = root.GetArray("entries");
                for (int i = 0; i < entries.Count; i++)
                {
                    if (entries[i].Type != JsonType.Object)
                    {
                        Error(documentName + ".json " + entries[i].Path + ": la entrada debe ser un objeto.");
                        continue;
                    }

                    result.Add((JsonObject)entries[i]);
                }
            }
            catch (JsonException ex)
            {
                Error(documentName + ".json: " + ex.Message);
            }

            return result;
        }

        /// <summary>Convierte cada entrada con <paramref name="parse"/>; los errores se registran con documento y clave.</summary>
        private readonly HashSet<string> _omitted = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// Entrada descartada por un error ya anotado (o por depender de otra descartada): las
        /// referencias a ella se omiten sin repetir el error en cascada.
        /// </summary>
        public bool Omitted(string id) => id != null && _omitted.Contains(id);

        public List<T> ParseAll<T>(string documentName, bool required, Func<JsonObject, T> parse) where T : class
        {
            var list = new List<T>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonObject entry in Entries(documentName, required))
            {
                string id = entry.GetString("id", "?");
                try
                {
                    if (!seen.Add(id)) throw new JsonException(entry.Path + ": clave duplicada.");
                    T value = parse(entry);
                    if (value != null) list.Add(value);
                    else _omitted.Add(id);
                }
                catch (Exception ex) when (ex is JsonException || ex is ArgumentException || ex is KeyNotFoundException)
                {
                    _omitted.Add(id);
                    Error(documentName + ".json [" + id + "]: " + ex.Message);
                }
            }

            return list;
        }

        public static string Id(JsonObject o, string prefix)
        {
            string id = o.GetString("id");
            if (!id.StartsWith(prefix, StringComparison.Ordinal) || id.Length <= prefix.Length)
            {
                throw new JsonException(o.Path + ".id: '" + id + "' debe empezar por '" + prefix + "'.");
            }

            for (int i = 0; i < id.Length; i++)
            {
                char c = id[i];
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '_'))
                {
                    throw new JsonException(o.Path + ".id: '" + id + "' contiene caracteres no permitidos.");
                }
            }

            return id;
        }

        /// <summary>Texto visible: obligatorio, sin saltos de línea, normalizado a mayúsculas militares.</summary>
        public static string Label(JsonObject o, string key)
        {
            string text = o.GetString(key).Trim();
            if (text.Length == 0) throw new JsonException(o.Path + "." + key + ": texto vacío.");
            if (text.IndexOf('\n') >= 0) throw new JsonException(o.Path + "." + key + ": salto de línea no permitido.");
            return text.ToUpper(CultureInfo.InvariantCulture);
        }

        public static double Number(JsonObject o, string key, double min, double max)
        {
            double value = o.GetDouble(key);
            if (!SafeNumber.IsUsable(value) || value < min || value > max)
            {
                throw new JsonException(o.Path + "." + key + ": " + value.ToString("R", CultureInfo.InvariantCulture)
                    + " fuera de rango [" + min.ToString(CultureInfo.InvariantCulture) + ", " + max.ToString(CultureInfo.InvariantCulture) + "].");
            }

            return value;
        }

        public static double Number(JsonObject o, string key, double min, double max, double fallback)
        {
            return o.Has(key) ? Number(o, key, min, max) : fallback;
        }

        public static int Integer(JsonObject o, string key, int min, int max)
        {
            int value = o.GetInt(key);
            if (value < min || value > max)
            {
                throw new JsonException(o.Path + "." + key + ": " + value + " fuera de rango [" + min + ", " + max + "].");
            }

            return value;
        }

        public static int Integer(JsonObject o, string key, int min, int max, int fallback)
        {
            return o.Has(key) ? Integer(o, key, min, max) : fallback;
        }

        public ItemId Item(JsonObject o, string key)
        {
            string id = o.GetString(key);
            ItemId item;
            if (Items == null || !Items.TryGet(id, out item))
            {
                throw new JsonException(o.Path + "." + key + ": artículo desconocido '" + id + "'.");
            }

            return item;
        }

        /// <summary>Lista [{"item": "...", "amount": n}] → paquete de artículos.</summary>
        public ItemBundle Bundle(JsonObject o, string key, bool optional = false)
        {
            JsonArray array = o.GetArray(key, optional);
            var list = new List<ItemAmount>(array.Count);
            for (int i = 0; i < array.Count; i++)
            {
                JsonObject entry = array[i].AsObject();
                list.Add(new ItemAmount(Item(entry, "item"), Number(entry, "amount", 0, SafeNumber.MaxAmount)));
            }

            return list.Count == 0 ? ItemBundle.Empty : new ItemBundle(list);
        }

        /// <summary>Lista [{"stat": "...", "kind": "percent", "value": 0.1}] → modificadores validados.</summary>
        public static IReadOnlyList<StatModifier> Modifiers(JsonObject o, string key)
        {
            JsonArray array = o.GetArray(key, true);
            var list = new List<StatModifier>(array.Count);
            for (int i = 0; i < array.Count; i++)
            {
                JsonObject entry = array[i].AsObject();
                string stat = entry.GetString("stat");
                if (!StatKeys.IsKnown(stat)) throw new JsonException(entry.Path + ".stat: clave de estadística no reconocida '" + stat + "'.");
                ModifierKind kind = entry.GetEnum<ModifierKind>("kind");
                double value = Number(entry, "value", -1e6, 1e6);
                if (kind == ModifierKind.Multiply && value <= 0) throw new JsonException(entry.Path + ".value: el factor debe ser positivo.");
                if (kind == ModifierKind.Percent && value <= -1) throw new JsonException(entry.Path + ".value: porcentaje menor o igual a -100 %.");
                list.Add(new StatModifier(stat, kind, value));
            }

            return list;
        }
    }
}
