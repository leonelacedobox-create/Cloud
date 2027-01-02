using System;
using System.Collections.Generic;
using System.Globalization;

namespace Retaguardia.Core.Json
{
    public enum JsonType
    {
        Null,
        Bool,
        Number,
        String,
        Array,
        Object,
    }

    /// <summary>Error de formato o de esquema JSON, con la ruta del elemento afectado.</summary>
    public sealed class JsonException : Exception
    {
        public JsonException(string message) : base(message)
        {
        }
    }

    /// <summary>
    /// Árbol JSON mínimo en C# puro (sin dependencias de motor ni de System.Text.Json), usado
    /// por catálogos de datos y partidas guardadas. Los objetos conservan el orden de
    /// inserción de claves para que la escritura sea determinista.
    /// </summary>
    public abstract class JsonValue
    {
        public abstract JsonType Type { get; }

        public virtual string Path { get; internal set; } = "$";

        public static JsonValue From(string value) => value == null ? (JsonValue)JsonNull.Instance : new JsonString(value);

        public static JsonValue From(double value) => new JsonNumber(value);

        public static JsonValue From(long value) => new JsonNumber(value);

        public static JsonValue From(bool value) => value ? JsonBool.True : JsonBool.False;

        public JsonObject AsObject()
        {
            if (this is JsonObject o) return o;
            throw new JsonException(Path + ": se esperaba objeto, hay " + Type + ".");
        }

        public JsonArray AsArray()
        {
            if (this is JsonArray a) return a;
            throw new JsonException(Path + ": se esperaba lista, hay " + Type + ".");
        }

        public string AsString()
        {
            if (this is JsonString s) return s.Value;
            throw new JsonException(Path + ": se esperaba texto, hay " + Type + ".");
        }

        public double AsDouble()
        {
            if (this is JsonNumber n) return n.Value;
            throw new JsonException(Path + ": se esperaba número, hay " + Type + ".");
        }

        /// <summary>
        /// Entero de 64 bits. Los números JSON son dobles: <see cref="long.MaxValue"/> (centinela de «sin plazo») se escribe
        /// como 2^63, que no cabe en un entero de 64 bits, y la conversión directa de ese doble no da el mismo resultado en
        /// todos los entornos de ejecución (.NET 8 da <see cref="long.MinValue"/>). Desde 0.0.93 los extremos se saturan de forma
        /// determinista: 2^63 vuelve a ser <see cref="long.MaxValue"/> y -2^63 <see cref="long.MinValue"/>; lo que queda fuera
        /// de esos extremos es un error de datos.
        /// </summary>
        public long AsLong()
        {
            double d = AsDouble();
            if (d != Math.Floor(d) || d < TwoTo63Negative || d > TwoTo63)
            {
                throw new JsonException(Path + ": se esperaba entero, hay " + d.ToString("R", CultureInfo.InvariantCulture) + ".");
            }

            if (d == TwoTo63) return long.MaxValue;
            if (d == TwoTo63Negative) return long.MinValue;
            return (long)d;
        }

        /// <summary>2^63: el doble más próximo a <see cref="long.MaxValue"/>, que lo excede en uno.</summary>
        public const double TwoTo63 = 9223372036854775808.0;

        /// <summary>-2^63: exactamente <see cref="long.MinValue"/>.</summary>
        public const double TwoTo63Negative = -9223372036854775808.0;

        /// <summary>
        /// Mayor entero que un doble representa sin pérdida (2^53). Un entero de estado por encima de este valor que no sea
        /// una potencia de dos (los centinelas de 64 bits lo son) perdería precisión en el archivo: la auditoría de carga lo
        /// señala (0.0.93).
        /// </summary>
        public const double ExactIntegerLimit = 9007199254740992.0;

        public int AsInt()
        {
            long l = AsLong();
            if (l < int.MinValue || l > int.MaxValue)
            {
                throw new JsonException(Path + ": entero fuera de rango.");
            }

            return (int)l;
        }

        public bool AsBool()
        {
            if (this is JsonBool b) return b.Value;
            throw new JsonException(Path + ": se esperaba booleano, hay " + Type + ".");
        }

        public override string ToString() => JsonWriter.Write(this, false);
    }

    public sealed class JsonNull : JsonValue
    {
        public static readonly JsonNull Instance = new JsonNull();

        private JsonNull()
        {
        }

        public override JsonType Type => JsonType.Null;

        public override string Path { get => "$"; internal set { } }
    }

    public sealed class JsonBool : JsonValue
    {
        public static readonly JsonBool True = new JsonBool(true);
        public static readonly JsonBool False = new JsonBool(false);

        private JsonBool(bool value)
        {
            Value = value;
        }

        public bool Value { get; }

        public override JsonType Type => JsonType.Bool;

        public override string Path { get => "$"; internal set { } }
    }

    public sealed class JsonNumber : JsonValue
    {
        public JsonNumber(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                throw new JsonException("JSON no admite NaN ni infinitos.");
            }

            Value = value;
        }

        public double Value { get; }

        public override JsonType Type => JsonType.Number;
    }

    public sealed class JsonString : JsonValue
    {
        public JsonString(string value)
        {
            Value = value ?? throw new ArgumentNullException(nameof(value));
        }

        public string Value { get; }

        public override JsonType Type => JsonType.String;
    }

    public sealed class JsonArray : JsonValue
    {
        private readonly List<JsonValue> _items = new List<JsonValue>();

        public override JsonType Type => JsonType.Array;

        public int Count => _items.Count;

        public JsonValue this[int index] => _items[index];

        public IReadOnlyList<JsonValue> Items => _items;

        public JsonArray Add(JsonValue value)
        {
            _items.Add(value ?? JsonNull.Instance);
            return this;
        }

        public JsonArray Add(string value) => Add(From(value));

        public JsonArray Add(double value) => Add(From(value));

        public JsonArray Add(long value) => Add(From(value));

        public JsonArray Add(bool value) => Add(From(value));
    }

    public sealed class JsonObject : JsonValue
    {
        private readonly List<string> _keys = new List<string>();
        private readonly Dictionary<string, JsonValue> _values = new Dictionary<string, JsonValue>(StringComparer.Ordinal);

        public override JsonType Type => JsonType.Object;

        public int Count => _keys.Count;

        /// <summary>Claves en orden de inserción.</summary>
        public IReadOnlyList<string> Keys => _keys;

        public JsonValue this[string key]
        {
            get
            {
                JsonValue value;
                if (!_values.TryGetValue(key, out value))
                {
                    throw new JsonException(Path + ": falta el campo obligatorio '" + key + "'.");
                }

                return value;
            }
        }

        public bool Has(string key) => _values.ContainsKey(key);

        public bool TryGet(string key, out JsonValue value) => _values.TryGetValue(key, out value);

        public JsonObject Set(string key, JsonValue value)
        {
            if (key == null) throw new ArgumentNullException(nameof(key));
            if (!_values.ContainsKey(key))
            {
                _keys.Add(key);
            }

            _values[key] = value ?? JsonNull.Instance;
            return this;
        }

        public JsonObject Set(string key, string value) => Set(key, From(value));

        public JsonObject Set(string key, double value) => Set(key, From(value));

        public JsonObject Set(string key, long value) => Set(key, From(value));

        public JsonObject Set(string key, int value) => Set(key, From((long)value));

        public JsonObject Set(string key, bool value) => Set(key, From(value));

        public bool Remove(string key)
        {
            if (!_values.Remove(key)) return false;
            _keys.Remove(key);
            return true;
        }

        public string GetString(string key) => this[key].AsString();

        public string GetString(string key, string fallback) => _values.TryGetValue(key, out JsonValue v) && v.Type != JsonType.Null ? v.AsString() : fallback;

        public double GetDouble(string key) => this[key].AsDouble();

        public double GetDouble(string key, double fallback) => _values.TryGetValue(key, out JsonValue v) && v.Type != JsonType.Null ? v.AsDouble() : fallback;

        public long GetLong(string key) => this[key].AsLong();

        public long GetLong(string key, long fallback) => _values.TryGetValue(key, out JsonValue v) && v.Type != JsonType.Null ? v.AsLong() : fallback;

        public int GetInt(string key) => this[key].AsInt();

        public int GetInt(string key, int fallback) => _values.TryGetValue(key, out JsonValue v) && v.Type != JsonType.Null ? v.AsInt() : fallback;

        public bool GetBool(string key) => this[key].AsBool();

        public bool GetBool(string key, bool fallback) => _values.TryGetValue(key, out JsonValue v) && v.Type != JsonType.Null ? v.AsBool() : fallback;

        public JsonObject GetObject(string key) => this[key].AsObject();

        public JsonArray GetArray(string key) => this[key].AsArray();

        public JsonArray GetArray(string key, bool optional)
        {
            if (optional && (!_values.TryGetValue(key, out JsonValue v) || v.Type == JsonType.Null))
            {
                return new JsonArray();
            }

            return this[key].AsArray();
        }

        public TEnum GetEnum<TEnum>(string key) where TEnum : struct
        {
            string text = GetString(key);
            TEnum result;
            if (!Enum.TryParse(text, true, out result) || !Enum.IsDefined(typeof(TEnum), result))
            {
                throw new JsonException(Path + "." + key + ": valor '" + text + "' no válido para " + typeof(TEnum).Name + ".");
            }

            return result;
        }

        public TEnum GetEnum<TEnum>(string key, TEnum fallback) where TEnum : struct
        {
            return Has(key) ? GetEnum<TEnum>(key) : fallback;
        }
    }
}
