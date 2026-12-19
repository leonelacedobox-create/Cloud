using System;
using System.Globalization;
using System.Text;

namespace Retaguardia.Core.Json
{
    /// <summary>
    /// Analizador JSON estricto (RFC 8259) con límite de profundidad y de tamaño: apto para
    /// datos no confiables (importación de partidas pegadas por el jugador).
    /// </summary>
    public static class JsonReader
    {
        public const int MaxDepth = 128;
        public const int MaxLength = 64 * 1024 * 1024;

        public static JsonValue Parse(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            if (text.Length > MaxLength) throw new JsonException("Documento JSON demasiado grande.");
            var parser = new Parser(text);
            parser.SkipWhitespace();
            JsonValue value = parser.ParseValue("$", 0);
            parser.SkipWhitespace();
            if (!parser.AtEnd)
            {
                throw parser.Error("contenido adicional tras el valor raíz");
            }

            return value;
        }

        public static JsonObject ParseObject(string text) => Parse(text).AsObject();

        private sealed class Parser
        {
            private readonly string _text;
            private int _pos;
            private readonly StringBuilder _sb = new StringBuilder();

            public Parser(string text)
            {
                _text = text;
                // BOM UTF-8 opcional.
                if (_text.Length > 0 && _text[0] == '\uFEFF') _pos = 1;
            }

            public bool AtEnd => _pos >= _text.Length;

            public JsonException Error(string what)
            {
                int line = 1, col = 1;
                for (int i = 0; i < _pos && i < _text.Length; i++)
                {
                    if (_text[i] == '\n') { line++; col = 1; } else { col++; }
                }

                return new JsonException("JSON inválido (línea " + line + ", columna " + col + "): " + what + ".");
            }

            public void SkipWhitespace()
            {
                while (_pos < _text.Length)
                {
                    char c = _text[_pos];
                    if (c == ' ' || c == '\t' || c == '\n' || c == '\r') _pos++;
                    else break;
                }
            }

            public JsonValue ParseValue(string path, int depth)
            {
                if (depth > MaxDepth) throw Error("anidamiento excesivo");
                if (AtEnd) throw Error("fin inesperado");
                char c = _text[_pos];
                JsonValue value;
                switch (c)
                {
                    case '{': value = ParseObject(path, depth); break;
                    case '[': value = ParseArray(path, depth); break;
                    case '"': value = new JsonString(ParseString()); break;
                    case 't': Expect("true"); return JsonBool.True;
                    case 'f': Expect("false"); return JsonBool.False;
                    case 'n': Expect("null"); return JsonNull.Instance;
                    default:
                        if (c == '-' || (c >= '0' && c <= '9')) { value = ParseNumber(); break; }
                        throw Error("carácter inesperado '" + c + "'");
                }

                value.Path = path;
                return value;
            }

            private JsonObject ParseObject(string path, int depth)
            {
                var obj = new JsonObject();
                _pos++;
                SkipWhitespace();
                if (Peek('}')) { _pos++; return obj; }
                while (true)
                {
                    SkipWhitespace();
                    if (!Peek('"')) throw Error("se esperaba clave entre comillas");
                    string key = ParseString();
                    if (obj.Has(key)) throw Error("clave duplicada '" + key + "'");
                    SkipWhitespace();
                    if (!Peek(':')) throw Error("se esperaba ':'");
                    _pos++;
                    SkipWhitespace();
                    obj.Set(key, ParseValue(path + "." + key, depth + 1));
                    SkipWhitespace();
                    if (Peek(',')) { _pos++; continue; }
                    if (Peek('}')) { _pos++; return obj; }
                    throw Error("se esperaba ',' o '}'");
                }
            }

            private JsonArray ParseArray(string path, int depth)
            {
                var array = new JsonArray();
                _pos++;
                SkipWhitespace();
                if (Peek(']')) { _pos++; return array; }
                while (true)
                {
                    SkipWhitespace();
                    array.Add(ParseValue(path + "[" + array.Count + "]", depth + 1));
                    SkipWhitespace();
                    if (Peek(',')) { _pos++; continue; }
                    if (Peek(']')) { _pos++; return array; }
                    throw Error("se esperaba ',' o ']'");
                }
            }

            private string ParseString()
            {
                _pos++; // comilla de apertura
                _sb.Clear();
                while (true)
                {
                    if (AtEnd) throw Error("texto sin cerrar");
                    char c = _text[_pos++];
                    if (c == '"') return _sb.ToString();
                    if (c < 0x20) throw Error("carácter de control en texto");
                    if (c != '\\') { _sb.Append(c); continue; }
                    if (AtEnd) throw Error("escape incompleto");
                    char e = _text[_pos++];
                    switch (e)
                    {
                        case '"': _sb.Append('"'); break;
                        case '\\': _sb.Append('\\'); break;
                        case '/': _sb.Append('/'); break;
                        case 'b': _sb.Append('\b'); break;
                        case 'f': _sb.Append('\f'); break;
                        case 'n': _sb.Append('\n'); break;
                        case 'r': _sb.Append('\r'); break;
                        case 't': _sb.Append('\t'); break;
                        case 'u':
                            if (_pos + 4 > _text.Length) throw Error("escape unicode incompleto");
                            int code;
                            if (!int.TryParse(_text.Substring(_pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                                throw Error("escape unicode inválido");
                            _sb.Append((char)code);
                            _pos += 4;
                            break;
                        default: throw Error("escape desconocido '\\" + e + "'");
                    }
                }
            }

            private JsonNumber ParseNumber()
            {
                int start = _pos;
                if (Peek('-')) _pos++;
                if (AtEnd) throw Error("número incompleto");
                if (Peek('0')) _pos++;
                else if (char.IsDigit(_text[_pos])) { while (!AtEnd && char.IsDigit(_text[_pos])) _pos++; }
                else throw Error("número inválido");
                if (Peek('.'))
                {
                    _pos++;
                    if (AtEnd || !char.IsDigit(_text[_pos])) throw Error("decimales inválidos");
                    while (!AtEnd && char.IsDigit(_text[_pos])) _pos++;
                }

                if (Peek('e') || Peek('E'))
                {
                    _pos++;
                    if (Peek('+') || Peek('-')) _pos++;
                    if (AtEnd || !char.IsDigit(_text[_pos])) throw Error("exponente inválido");
                    while (!AtEnd && char.IsDigit(_text[_pos])) _pos++;
                }

                double value;
                if (!double.TryParse(_text.Substring(start, _pos - start), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                    || double.IsInfinity(value))
                {
                    throw Error("número fuera de rango");
                }

                return new JsonNumber(value);
            }

            private void Expect(string literal)
            {
                if (string.CompareOrdinal(_text, _pos, literal, 0, literal.Length) != 0) throw Error("se esperaba '" + literal + "'");
                _pos += literal.Length;
            }

            private bool Peek(char c) => _pos < _text.Length && _text[_pos] == c;
        }
    }
}
