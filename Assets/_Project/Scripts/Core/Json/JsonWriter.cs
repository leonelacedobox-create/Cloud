using System.Globalization;
using System.Text;

namespace Retaguardia.Core.Json
{
    /// <summary>Serializador JSON determinista (orden de claves de inserción, números round-trip).</summary>
    public static class JsonWriter
    {
        public static string Write(JsonValue value, bool pretty = true)
        {
            var sb = new StringBuilder(1024);
            Append(sb, value ?? JsonNull.Instance, pretty, 0);
            return sb.ToString();
        }

        private static void Append(StringBuilder sb, JsonValue value, bool pretty, int indent)
        {
            switch (value.Type)
            {
                case JsonType.Null: sb.Append("null"); break;
                case JsonType.Bool: sb.Append(((JsonBool)value).Value ? "true" : "false"); break;
                case JsonType.Number: AppendNumber(sb, ((JsonNumber)value).Value); break;
                case JsonType.String: AppendString(sb, ((JsonString)value).Value); break;
                case JsonType.Array:
                {
                    var array = (JsonArray)value;
                    if (array.Count == 0) { sb.Append("[]"); break; }
                    sb.Append('[');
                    for (int i = 0; i < array.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        NewLine(sb, pretty, indent + 1);
                        Append(sb, array[i], pretty, indent + 1);
                    }

                    NewLine(sb, pretty, indent);
                    sb.Append(']');
                    break;
                }

                case JsonType.Object:
                {
                    var obj = (JsonObject)value;
                    if (obj.Count == 0) { sb.Append("{}"); break; }
                    sb.Append('{');
                    for (int i = 0; i < obj.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        NewLine(sb, pretty, indent + 1);
                        string key = obj.Keys[i];
                        AppendString(sb, key);
                        sb.Append(pretty ? ": " : ":");
                        Append(sb, obj[key], pretty, indent + 1);
                    }

                    NewLine(sb, pretty, indent);
                    sb.Append('}');
                    break;
                }
            }
        }

        private static void AppendNumber(StringBuilder sb, double value)
        {
            if (value == System.Math.Floor(value) && System.Math.Abs(value) < 1e15)
            {
                sb.Append(((long)value).ToString(CultureInfo.InvariantCulture));
            }
            else
            {
                sb.Append(value.ToString("R", CultureInfo.InvariantCulture));
            }
        }

        private static void AppendString(StringBuilder sb, string text)
        {
            sb.Append('"');
            foreach (char c in text)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20)
                        {
                            sb.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }

                        break;
                }
            }

            sb.Append('"');
        }

        private static void NewLine(StringBuilder sb, bool pretty, int indent)
        {
            if (!pretty) return;
            sb.Append('\n');
            sb.Append(' ', indent * 2);
        }
    }
}
